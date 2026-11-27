using TndZip.Core.Create;
using TndZip.Core.SevenZip;

namespace TndZip.Core.Extract;

public enum PasswordNeed { NotNeeded, Needed }

/// <summary>FileCount is null when the extracted folder could not be listed. UnpackedInner: the archive held just one ZIP, and that one was extracted too.</summary>
public sealed record ExtractResult(string FolderPath, int? FileCount = null, bool UnpackedInner = false);

public sealed class WrongPasswordException() : Exception("パスワードが違います。");

public sealed class ExtractJob(ISevenZipRunner runner)
{
    /// <summary>How long to wait for another program to let go of the extracted files before giving up on the move.</summary>
    internal TimeSpan MoveWait { get; init; } = TimeSpan.FromSeconds(30);

    // Design 7, step 1. "-p" with stdin closed avoids a prompt (without -p an encrypted 7z gives 255, indistinguishable from damage).
    public async Task<PasswordNeed> ProbeAsync(string archivePath, CancellationToken ct)
    {
        var r = await runner.RunAsync(["l", "-slt", "-p", archivePath], null, null, ct);
        if (r.ExitCode == 0)
            return ArchiveListing.Parse(r.StdOut).HasEncrypted ? PasswordNeed.Needed : PasswordNeed.NotNeeded;
        if (r.StdErr.Contains("Cannot open encrypted archive")) return PasswordNeed.Needed;
        throw new UserFacingException("この形式は展開できないか、ファイルが壊れています。") { Data = { ["7z"] = r.StdErr } };
    }

    // Design 7, steps 2-6.
    public async Task<ExtractResult> RunAsync(string archivePath, string destinationParent, string password,
        IProgress<int>? progress, CancellationToken ct)
    {
        const string cannotWrite = "展開先に書き込めません。展開先を変更してください。";
        var tmp = TempFolder.Create(destinationParent, cannotWrite);
        string? tmpInner = null; // a second work folder, when the archive holds just one ZIP
        var root = tmp;          // the work folder that holds what the user gets
        ExtractResult result;
        var keep = false; // true when the extracted files stay in root because they could not be moved
        try
        {
            var r = await ExtractToAsync(archivePath, tmp, password, progress, ct);
            if (r.ExitCode != 0)
            {
                if (r.StdErr.Contains("Wrong password")) throw new WrongPasswordException();
                throw new UserFacingException("展開できませんでした。ファイルが壊れているか、この形式に対応していない可能性があります。")
                { Data = { ["7z"] = r.StdErr } };
            }

            // A ZIP made with "hide file names" holds just one ZIP: go on and extract that one, with the same password.
            // One level only. If it does not open (a password of its own, damage) or is empty, the inner ZIP is handed over as before.
            if (LoneZip(tmp) is { } inner)
            {
                tmpInner = TempFolder.Create(destinationParent, cannotWrite);
                var ri = await ExtractToAsync(inner, tmpInner, password, progress, ct);
                if (ri.ExitCode == 0 && Directory.EnumerateFileSystemEntries(tmpInner).Any()) root = tmpInner;
                else
                {
                    var failed = tmpInner;
                    tmpInner = null;
                    if (!await TempFolder.DeleteAsync(failed))
                        throw new UserFacingException($"作業用の一時フォルダーを消せませんでした: {failed}。手で削除してから、もう一度展開してください。");
                }
            }

            // A single top-level folder is lifted one level so that "name\name\" is not created.
            var top = Directory.GetFileSystemEntries(root);
            var single = top.Length == 1 && File.GetAttributes(top[0]).HasFlag(FileAttributes.Directory);
            var source = single ? top[0] : root;
            var name = single ? Path.GetFileName(top[0]) : OutputNaming.ExtractFolderName(archivePath);
            var final = OutputNaming.MakeUnique(Path.Combine(destinationParent, name));
            Exception? blocked;
            try { blocked = await TempFolder.MoveAsync(() => Directory.Move(source, final), final, MoveWait, ct); }
            catch (IOException e) when (TempFolder.PathExists(final))
            {
                throw new UserFacingException("フォルダーができたため、展開した物を置けませんでした。もう一度展開してください。", e);
            }
            if (blocked is not null)
            {
                keep = true; // the extraction itself succeeded: do not throw the files away
                throw new UserFacingException(
                    $"展開は済みましたが、ほかのプログラム (ウイルス対策ソフトなど) がファイルを使っているため、フォルダーを移せませんでした。展開した物は {source} にあります。",
                    blocked);
            }
            result = new ExtractResult(final, CountFiles(final), root != tmp);
        }
        catch (Exception e)
        {
            // The original exception wins. A folder whose files could not be moved stays; the other work folder still goes.
            foreach (var folder in new[] { tmp, tmpInner })
                if (folder is not null && !(keep && folder == root)) await TempFolder.DeleteAfterFailureAsync(folder, e);
            throw;
        }
        foreach (var folder in new[] { tmp, tmpInner })
            if (folder is not null && !await TempFolder.DeleteAsync(folder))
                throw new UserFacingException($"作業用の一時フォルダーを消せませんでした: {folder}。手で削除してください。展開した物は {result.FolderPath} にできています。");
        return result;
    }

    Task<SevenZipResult> ExtractToAsync(string archive, string folder, string password, IProgress<int>? progress, CancellationToken ct) =>
        runner.RunAsync(["x", archive, "-o" + folder, "-snz", "-bso0"], password.Length > 0 ? password : null, progress, ct);

    // The only thing in the folder, and a .zip file (not a folder or a link named like one).
    static string? LoneZip(string folder)
    {
        var top = Directory.GetFileSystemEntries(folder);
        if (top.Length != 1 || !top[0].EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return null;
        return (File.GetAttributes(top[0]) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0 ? top[0] : null;
    }

    // Only for the done screen: a folder that cannot be listed must not turn a finished extraction into a failure.
    static int? CountFiles(string folder)
    {
        try { return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Count(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
