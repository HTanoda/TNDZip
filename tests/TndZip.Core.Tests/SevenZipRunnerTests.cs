using System.Security.Cryptography;
using TndZip.Core.SevenZip;

namespace TndZip.Core.Tests;

public class SevenZipRunnerTests
{
    private static void WriteRandom(string path, int bytes)
    {
        var buf = new byte[bytes];
        RandomNumberGenerator.Fill(buf);
        File.WriteAllBytes(path, buf);
    }

    private static async Task<string> CreateEncryptedZip(TempDir dir, SevenZipRunner runner)
    {
        var src = dir.File("sample.txt");
        File.WriteAllText(src, "架空のテスト内容");
        var zip = dir.File("out.zip");
        var r = await runner.RunAsync(
            ["a", "-tzip", "-mem=AES256", "-p", "-bso0", zip, src], "Abc-123", null, default);
        Assert.Equal(0, r.ExitCode);
        return zip;
    }

    [Fact]
    public async Task Run_ReturnsZero_ForVersionBanner()
    {
        var r = await TestSupport.Runner().RunAsync(["i"], null, null, default);
        Assert.Equal(0, r.ExitCode);
        Assert.Contains("7-Zip", r.StdOut);
    }

    [Fact]
    public async Task Run_PassesPasswordByStdin_OnCreate()
    {
        using var dir = new TempDir();
        var runner = TestSupport.Runner();
        var zip = await CreateEncryptedZip(dir, runner);

        var ok = await runner.RunAsync(["t", zip], "Abc-123", null, default);
        Assert.Equal(0, ok.ExitCode);
        var bad = await runner.RunAsync(["t", zip], "Zzz-999", null, default);
        Assert.Equal(2, bad.ExitCode);
    }

    [Fact]
    public async Task Run_ClosedStdin_OnEncryptedArchive_DoesNotHang()
    {
        using var dir = new TempDir();
        var runner = TestSupport.Runner();
        var zip = await CreateEncryptedZip(dir, runner);

        var task = runner.RunAsync(["t", zip], null, null, default);
        Assert.Same(task, await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(10))));
        Assert.NotEqual(0, (await task).ExitCode);
    }

    [Fact]
    public async Task Run_ReportsProgress()
    {
        using var dir = new TempDir();
        var src = dir.File("big.bin");
        WriteRandom(src, 30 * 1024 * 1024);
        var values = new List<int>();
        var progress = new SyncProgress(values.Add);

        var r = await TestSupport.Runner().RunAsync(
            ["a", "-tzip", "-mx=1", "-bso0", dir.File("big.zip"), src], null, progress, default);

        Assert.Equal(0, r.ExitCode);
        Assert.NotEmpty(values);
        Assert.All(values, v => Assert.InRange(v, 0, 100));
    }

    [Fact]
    public async Task Run_Cancel_KillsProcess_AndThrows()
    {
        using var dir = new TempDir();
        var src = dir.File("huge.bin");
        WriteRandom(src, 200 * 1024 * 1024);
        var outFile = dir.File("huge.7z");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(0.3));

        var sw = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TestSupport.Runner().RunAsync(
            ["a", "-t7z", "-mx=9", "-bso0", outFile, src], null, null, cts.Token));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));

        File.Delete(outFile); // throws if a process still holds it
    }

    [Fact]
    public async Task Run_ReadsJapaneseNames_AsUtf8()
    {
        using var dir = new TempDir();
        var src = dir.File("架空の資料.txt");
        File.WriteAllText(src, "x");
        var zip = dir.File("jp.zip");
        var runner = TestSupport.Runner();
        var a = await runner.RunAsync(["a", "-tzip", "-bso0", zip, src], null, null, default);
        Assert.Equal(0, a.ExitCode);

        var l = await runner.RunAsync(["l", "-slt", zip], null, null, default);
        Assert.Contains("架空の資料.txt", l.StdOut);
    }

    // Progress<T> posts to the thread pool; this one calls back inline so the test sees values at once.
    private sealed class SyncProgress(Action<int> a) : IProgress<int>
    {
        public void Report(int value) => a(value);
    }
}
