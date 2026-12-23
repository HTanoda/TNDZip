using System.Text.RegularExpressions;
using TndZip.Core.Create;
using TndZip.Core.SevenZip;

namespace TndZip.Core.Extract;

public enum PasswordNeed { NotNeeded, Needed }

/// <summary>FileCount is null when the extracted folder could not be listed. UnpackedInner: the archive held just one ZIP, and that one was extracted too.</summary>
public sealed record ExtractResult(string FolderPath, int? FileCount = null, bool UnpackedInner = false);

public sealed class WrongPasswordException() : Exception("パスワードが違います。");

public sealed partial class ExtractJob(ISevenZipRunner runner)
{
    /// <summary>How long to wait for another program to let go of a folder before giving up on renaming it.</summary>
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
        var entries = await ListAsync(archivePath, password, ct);
        if (entries is not [{ IsFolder: false } only] || !only.Path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            var folder = await ExtractToNewFolderAsync(archivePath, entries, archivePath, destinationParent, password, progress, ct);
            return new ExtractResult(folder, CountFiles(folder));
        }

        // A ZIP made with "hide file names" holds just one ZIP: go on and extract that one, with the same password.
        // One level only. If it does not open (a password of its own, damage) or is empty, the inner ZIP is handed over.
        var tmp = TempFolder.Create(destinationParent, CannotWrite);
        ExtractResult result;
        var keep = false; // true when the inner ZIP stays in tmp because it could not be moved
        try
        {
            await ExtractToAsync(archivePath, tmp, password, progress, ct);
            var final = LoneZip(tmp) is { } inner
                ? await TryExtractInnerAsync(inner, archivePath, destinationParent, password, progress, ct) : null;
            var unpacked = final is not null;
            if (final is null)
            {
                (final, var blocked) = await MoveToNewFolderAsync(tmp, destinationParent, OutputNaming.ExtractFolderName(archivePath), ct);
                if (blocked is not null)
                {
                    keep = true; // the extraction itself succeeded: do not throw the files away
                    throw new UserFacingException(
                        $"展開は済みましたが、ほかのプログラム (ウイルス対策ソフトなど) がファイルを使っているため、フォルダーを移せませんでした。展開した物は {tmp} にあります。",
                        blocked);
                }
            }
            result = new ExtractResult(final, CountFiles(final), unpacked);
        }
        catch (Exception e)
        {
            if (!keep) await TempFolder.DeleteAfterFailureAsync(tmp, e); // the original exception wins
            throw;
        }
        if (!await TempFolder.DeleteAsync(tmp))
            throw new UserFacingException($"作業用の一時フォルダーを消せませんでした: {tmp}。手で削除してください。展開した物は {result.FolderPath} にできています。");
        return result;
    }

    const string CannotWrite = "展開先に書き込めません。展開先を変更してください。";

    // Null when the inner ZIP does not open or is empty.
    async Task<string?> TryExtractInnerAsync(string inner, string outerPath, string destinationParent, string password,
        IProgress<int>? progress, CancellationToken ct)
    {
        var entries = await ListAsync(inner, password, ct);
        if (entries.Count == 0) return null;
        try { return await ExtractToNewFolderAsync(inner, entries, outerPath, destinationParent, password, progress, ct); }
        catch (Exception e) when (e is WrongPasswordException or UserFacingException && e.Data["cleanup"] is null) { return null; }
    }

    // Extracts straight into the final folder. Windows refuses to rename a folder while any file below it is open, and
    // antivirus can keep just-written files open for longer than anyone wants to wait, so nothing is moved afterwards.
    async Task<string> ExtractToNewFolderAsync(string archive, IReadOnlyList<ArchiveEntry> entries, string namePath,
        string destinationParent, string password, IProgress<int>? progress, CancellationToken ct)
    {
        // The new folder is made under a temporary name and renamed while empty: unlike CreateDirectory, a rename fails when
        // the name exists, so the folder deleted after a failure is always our own.
        var tmp = TempFolder.Create(destinationParent, CannotWrite);
        string final;
        try
        {
            (final, var blocked) = await MoveToNewFolderAsync(tmp, destinationParent,
                SingleRoot(entries) ?? OutputNaming.ExtractFolderName(namePath), ct);
            if (blocked is not null) throw new UserFacingException(CannotWrite, blocked);
        }
        catch (Exception e)
        {
            await TempFolder.DeleteAfterFailureAsync(tmp, e);
            throw;
        }
        try { await ExtractToAsync(archive, final, password, progress, ct); }
        catch (Exception e)
        {
            await TempFolder.DeleteAfterFailureAsync(final, e);
            throw;
        }
        return final;
    }

    // Blocked is the last refusal when another program held the folder for all of MoveWait.
    async Task<(string Final, Exception? Blocked)> MoveToNewFolderAsync(string source, string parent, string name, CancellationToken ct)
    {
        // Windows drops trailing spaces and dots, 7-Zip does not: without this the two would use different folders.
        name = name.TrimEnd(' ', '.');
        if (name.Length == 0) name = "archive";
        while (true)
        {
            var final = OutputNaming.MakeUnique(Path.Combine(parent, name));
            try { return (final, await TempFolder.MoveAsync(() => Directory.Move(source, final), final, MoveWait, ct)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && TempFolder.PathExists(final)) { } // taken just now: next number
        }
    }

    // Empty when the list cannot be read; the extraction that follows then reports why.
    async Task<IReadOnlyList<ArchiveEntry>> ListAsync(string archive, string password, CancellationToken ct)
    {
        var r = password.Length > 0
            ? await runner.RunAsync(["l", "-slt", archive], password, null, ct)
            : await runner.RunAsync(["l", "-slt", "-p", archive], null, null, ct);
        return r.ExitCode == 0 ? ArchiveListing.Parse(r.StdOut).Entries : [];
    }

    // -spe: when everything is under one folder with the same name as the target, that level is dropped ("name\name\" is not created).
    async Task ExtractToAsync(string archive, string folder, string password, IProgress<int>? progress, CancellationToken ct)
    {
        var r = await runner.RunAsync(["x", archive, "-o" + folder, "-spe", "-snz", "-bso0"],
            password.Length > 0 ? password : null, progress, ct);
        if (r.ExitCode == 0) return;
        if (r.StdErr.Contains("Wrong password")) throw new WrongPasswordException();
        throw new UserFacingException("展開できませんでした。ファイルが壊れているか、この形式に対応していない可能性があります。")
        { Data = { ["7z"] = r.StdErr } };
    }

    // The one top-level folder that holds everything, or null. The name comes from the archive: only a plain folder name is accepted.
    static string? SingleRoot(IReadOnlyList<ArchiveEntry> entries)
    {
        if (entries.Count == 0) return null;
        var root = entries[0].Path.Split('\\', '/')[0];
        var plain = root.Length > 0 && root == root.TrimEnd(' ', '.') && root.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && !ReservedName().IsMatch(root);
        return plain && entries.All(e => e.Path.StartsWith(root + "\\", StringComparison.Ordinal) || e.Path.StartsWith(root + "/", StringComparison.Ordinal) || e.IsFolder && e.Path == root)
            ? root : null;
    }

    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)\s*(\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ReservedName();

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
