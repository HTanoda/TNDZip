using System.Text;
using TndZip.Core.SevenZip;

namespace TndZip.Core.Create;

public sealed record CreateResult(string ArchivePath, int FileCount);

public sealed class CreateJob(ISevenZipRunner runner)
{
    const string VerifyFailed = "作った書庫を確かめられませんでした。もう一度作成してください。";

    // Steps follow design 6.4.
    public async Task<CreateResult> RunAsync(CreateOptions options, IProgress<int>? progress, CancellationToken ct)
    {
        var inputs = ValidateInputs(options);
        var password = options.Password;
        var hide = options.HideNames && password.Length > 0 && options.Preset == ArchivePreset.ZipAes256;

        var parent = Path.GetDirectoryName(Path.GetFullPath(options.OutputPath))!;
        var tmp = TempFolder.Create(parent, "保存先に書き込めません。保存先を変更してください。");
        CreateResult result;
        try
        {
            var listFile = Path.Combine(tmp, "input.txt");
            await File.WriteAllLinesAsync(listFile, inputs, new UTF8Encoding(false), ct);
            IReadOnlyList<string> listArgs = ["@" + listFile, "-scsUTF-8"];

            var name = Path.GetFileName(options.OutputPath);
            var built = Path.Combine(tmp, name);
            int count;
            if (hide)
            {
                // Inner ZIP without a password, checked before it is wrapped; its entries are what we count.
                Directory.CreateDirectory(Path.Combine(tmp, "inner"));
                var inner = Path.Combine(tmp, "inner", Path.GetFileNameWithoutExtension(name) + ".zip");
                await AddAsync(PresetArgs.For(options.Preset, false), inner, listArgs, null, progress, ct);
                count = (await VerifyAsync(inner, options.Preset, "", ct)).FileCount;
                await AddAsync(PresetArgs.ForOuterOfHiddenNames(options.Preset), built, [inner], password, null, ct);
                // The plain inner ZIP must not outlive the outer one, even for a moment longer than needed.
                try { File.Delete(inner); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                if (TempFolder.PathExists(inner))
                    throw new UserFacingException($"作業用の一時ファイルを消せませんでした: {inner}。手で削除してください。");
                await VerifyAsync(built, options.Preset, password, ct);
            }
            else
            {
                await AddAsync(PresetArgs.For(options.Preset, password.Length > 0), built, listArgs,
                    password.Length > 0 ? password : null, progress, ct);
                count = (await VerifyAsync(built, options.Preset, password, ct)).FileCount;
            }

            var final = OutputNaming.MakeUnique(options.OutputPath);
            Exception? blocked;
            try { blocked = await TempFolder.MoveAsync(() => File.Move(built, final), final, TimeSpan.FromSeconds(30), ct); }
            catch (IOException e) when (TempFolder.PathExists(final))
            {
                throw new UserFacingException("保存先に同じ名前のファイルができたため、書庫を置けませんでした。もう一度作成してください。", e);
            }
            if (blocked is not null)
                throw new UserFacingException(
                    "ほかのプログラム (ウイルス対策ソフトなど) が書庫を使っているため、保存先に置けませんでした。もう一度作成してください。", blocked);
            try { File.GetAttributes(final); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                throw new UserFacingException(VerifyFailed, e);
            }
            result = new CreateResult(final, count);
        }
        catch (Exception e)
        {
            await TempFolder.DeleteAfterFailureAsync(tmp, e); // the original exception wins
            throw;
        }
        if (!await TempFolder.DeleteAsync(tmp))
            throw new UserFacingException($"作業用の一時フォルダーを消せませんでした: {tmp}。手で削除してください。書庫は {result.ArchivePath} にできています。");
        return result;
    }

    async Task AddAsync(IReadOnlyList<string> head, string archive, IReadOnlyList<string> inputArgs,
        string? stdin, IProgress<int>? progress, CancellationToken ct)
    {
        var r = await runner.RunAsync([.. head, archive, .. inputArgs, "-bso0"], stdin, progress, ct);
        if (r.ExitCode == 0) return;
        var message = r.ExitCode == 1
            ? "読めないファイルがあるため、書庫を作れませんでした。ほかのアプリで開いていないか確かめてください。"
            : "書庫を作れませんでした。";
        throw new UserFacingException(message) { Data = { ["7z"] = r.StdErr } };
    }

    // t with the password, then l -slt; with a password every non-empty file must be encrypted by the chosen method.
    async Task<ArchiveListing> VerifyAsync(string archive, ArchivePreset preset, string password, CancellationToken ct)
    {
        var hasPw = password.Length > 0;
        var t = await runner.RunAsync(["t", archive, "-bso0"], hasPw ? password : null, null, ct);
        if (t.ExitCode != 0) throw VerifyError(t.StdErr);

        var seven = preset == ArchivePreset.SevenZip && hasPw;
        IReadOnlyList<string> listArgs = hasPw && !seven ? ["l", "-slt", "-p", archive] : ["l", "-slt", archive];
        var l = await runner.RunAsync(listArgs, seven ? password : null, null, ct);
        if (l.ExitCode != 0) throw VerifyError(l.StdErr);

        if (seven)
        {
            // Names are encrypted (-mhe=on) only if listing without the password fails; stdin is closed so 7-Zip cannot prompt.
            var noPw = await runner.RunAsync(["l", "-slt", "-p", archive], null, null, ct);
            if (noPw.ExitCode == 0 || !noPw.StdErr.Contains("Cannot open encrypted archive")) throw VerifyError(noPw.StdErr);
        }

        var listing = ArchiveListing.Parse(l.StdOut);
        if (listing.Entries.Count == 0) throw new UserFacingException(VerifyFailed);
        if (hasPw)
        {
            // Size 0 files are "Encrypted = -" in 7z, so only files with content are checked.
            var data = listing.Entries.Where(e => !e.IsFolder && e.Size >= 1).ToList();
            var marker = PresetArgs.ExpectedMethodMarker(preset);
            var methodOk = preset == ArchivePreset.SevenZip
                ? listing.AllMethods.Any(m => m.Contains(marker))
                : data.All(e => e.Method.Contains(marker));
            if (!data.All(e => e.Encrypted) || !methodOk) throw new UserFacingException(VerifyFailed);
        }
        return listing;
    }

    static UserFacingException VerifyError(string sevenZipStdErr) =>
        new(VerifyFailed) { Data = { ["7z"] = sevenZipStdErr } };

    static List<string> ValidateInputs(CreateOptions options)
    {
        if (options.InputPaths.Count == 0) throw new UserFacingException("入れるファイルがありません。");

        var full = new List<string>();
        var dirs = new List<string>();
        foreach (var p in options.InputPaths)
        {
            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
            FileAttributes attrs;
            try { attrs = File.GetAttributes(path); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                throw new UserFacingException($"ファイルが見つかりません: {Path.GetFileName(path)}", e);
            }
            full.Add(path);
            if (attrs.HasFlag(FileAttributes.Directory)) dirs.Add(path);
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in full)
        {
            var leaf = Path.GetFileName(path);
            if (!seen.Add(leaf))
                throw new UserFacingException($"同じ名前の項目が 2 つあります: {leaf}。片方を外してください。");
        }

        var outParent = Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(Path.GetFullPath(options.OutputPath))!);
        foreach (var d in dirs)
        {
            if (outParent.Equals(d, StringComparison.OrdinalIgnoreCase)
                || outParent.StartsWith(d + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new UserFacingException("保存先が、入れるフォルダーの中にあります。保存先を変更してください。");
        }
        return full;
    }
}
