using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace TndZip.Core.SevenZip;

public sealed record SevenZipResult(int ExitCode, string StdOut, string StdErr);

public interface ISevenZipRunner
{
    // stdinLine: null closes stdin at once; otherwise the line + "\n" is written, then stdin is closed.
    // progress: non-null adds -bsp1 and reports 0-100; null adds -bsp0.
    Task<SevenZipResult> RunAsync(IReadOnlyList<string> args, string? stdinLine,
        IProgress<int>? progress, CancellationToken ct);
}

public sealed partial class SevenZipRunner(string sevenZipExePath) : ISevenZipRunner
{
    // No BOM: a BOM would become the first character of the password.
    private static readonly UTF8Encoding Utf8 = new(false);

    [GeneratedRegex(@"(\d{1,3})%")]
    private static partial Regex PercentRegex();

    public async Task<SevenZipResult> RunAsync(IReadOnlyList<string> args, string? stdinLine,
        IProgress<int>? progress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(sevenZipExePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        foreach (var a in new[] { "-sccUTF-8", "-bse2", "-y", progress is null ? "-bsp0" : "-bsp1" })
            psi.ArgumentList.Add(a);

        ct.ThrowIfCancellationRequested();
        using var process = new Process { StartInfo = psi };
        try { process.Start(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new UserFacingException("7-Zip を起動できませんでした。詳細はログを確認してください。", e);
        }

        using var reg = ct.Register(() => TryKill(process));

        try
        {
            // Read both pipes at once so neither buffer can fill up and stall the process.
            var outTask = ReadAsync(process.StandardOutput, progress);
            var errTask = ReadAsync(process.StandardError, null);

            try
            {
                if (stdinLine is not null) await process.StandardInput.WriteAsync(stdinLine + "\n");
                process.StandardInput.Close();
            }
            catch (IOException) { } // process already exited (e.g. killed); its exit code tells the story

            await process.WaitForExitAsync(CancellationToken.None);
            var stdout = await outTask;
            var stderr = await errTask;
            ct.ThrowIfCancellationRequested();
            return new SevenZipResult(process.ExitCode, stdout, stderr);
        }
        catch
        {
            // Any other failure must not leave 7z running; the original exception goes up unchanged.
            TryKill(process);
            throw;
        }
    }

    // Kill can throw while the process is exiting; the callback runs inside Cancel(), so nothing may escape.
    private static void TryKill(Process process)
    {
        try { process.Kill(entireProcessTree: true); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
    }

    // 7-Zip separates progress updates with \r; ReadLineAsync splits on \r, \n and \r\n.
    private static async Task<string> ReadAsync(StreamReader reader, IProgress<int>? progress)
    {
        var sb = new StringBuilder();
        while (await reader.ReadLineAsync() is { } line)
        {
            sb.Append(line).Append('\n');
            if (progress is not null && PercentRegex().Match(line) is { Success: true } m
                && int.Parse(m.Groups[1].Value) is <= 100 and var pct)
                progress.Report(pct);
        }
        return sb.ToString();
    }
}

public static class SevenZipLocator
{
    public static string Find()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "7zip", "7z.exe");
        try { File.GetAttributes(path); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new UserFacingException("7-Zip (7z.exe) が見つかりません。インストールし直してください。", e);
        }
        return path;
    }
}
