using TndZip.Core.Create;
using TndZip.Core.SevenZip;

namespace TndZip.Core.Extract;

public enum PasswordNeed { NotNeeded, Needed }

public sealed record ExtractResult(string FolderPath);

public sealed class WrongPasswordException() : Exception("パスワードが違います。");

public sealed class ExtractJob(ISevenZipRunner runner)
{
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
        var tmp = TempFolder.Create(destinationParent, "展開先に書き込めません。展開先を変更してください。");
        ExtractResult result;
        try
        {
            var r = await runner.RunAsync(["x", archivePath, "-o" + tmp, "-snz", "-bso0"],
                password.Length > 0 ? password : null, progress, ct);
            if (r.ExitCode != 0)
            {
                if (r.StdErr.Contains("Wrong password")) throw new WrongPasswordException();
                throw new UserFacingException("展開できませんでした。ファイルが壊れているか、この形式に対応していない可能性があります。")
                { Data = { ["7z"] = r.StdErr } };
            }

            // A single top-level folder is lifted one level so that "name\name\" is not created.
            var top = Directory.GetFileSystemEntries(tmp);
            var single = top.Length == 1 && File.GetAttributes(top[0]).HasFlag(FileAttributes.Directory);
            var source = single ? top[0] : tmp;
            var name = single ? Path.GetFileName(top[0]) : OutputNaming.ExtractFolderName(archivePath);
            var final = OutputNaming.MakeUnique(Path.Combine(destinationParent, name));
            try { Directory.Move(source, final); }
            catch (IOException e) when (TempFolder.PathExists(final))
            {
                throw new UserFacingException("フォルダーができたため、展開した物を置けませんでした。もう一度展開してください。", e);
            }
            result = new ExtractResult(final);
        }
        catch (Exception e)
        {
            await TempFolder.DeleteAfterFailureAsync(tmp, e); // the original exception wins
            throw;
        }
        if (!await TempFolder.DeleteAsync(tmp))
            throw new UserFacingException($"作業用の一時フォルダーを消せませんでした: {tmp}。手で削除してください。展開した物は {result.FolderPath} にできています。");
        return result;
    }
}
