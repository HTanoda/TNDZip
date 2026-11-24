using TndZip.Core.Logging;

namespace TndZip.Core.Tests;

public class FileLogTests
{
    private static readonly DateTime Fixed = new(2026, 11, 24, 9, 5, 3);

    [Fact]
    public void Log_WritesLineFormat()
    {
        using var dir = new TempDir();
        var log = new FileLog(dir.Path, () => Fixed);

        log.Info("create", "開始");

        var lines = File.ReadAllLines(dir.File("app-20261124.log"));
        Assert.Equal(["2026-11-24 09:05:03 [INFO] create: 開始"], lines);
    }

    [Fact]
    public void Log_AppendsAndHasNoBom()
    {
        using var dir = new TempDir();
        var log = new FileLog(dir.Path, () => Fixed);

        log.Info("a", "1");
        log.Info("a", "2");

        var bytes = File.ReadAllBytes(dir.File("app-20261124.log"));
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal(2, File.ReadAllLines(dir.File("app-20261124.log")).Length);
    }

    [Fact]
    public void Log_Error_Includes7zOutput()
    {
        using var dir = new TempDir();
        var log = new FileLog(dir.Path, () => Fixed);
        var ex = new InvalidOperationException("boom");
        ex.Data["7z"] = "ERROR: x";

        log.Error("create", "失敗", ex);

        var text = File.ReadAllText(dir.File("app-20261124.log"));
        Assert.Contains("[ERROR] create: 失敗", text);
        Assert.Contains("System.InvalidOperationException: boom", text);
        Assert.Contains("ERROR: x", text);
    }

    [Fact]
    public void Log_Error_WritesInnerExceptions()
    {
        using var dir = new TempDir();
        var log = new FileLog(dir.Path, () => Fixed);
        var ex = new UserFacingException("外側の失敗", new IOException("内側の原因", new InvalidOperationException("さらに内側")));

        log.Error("create", "失敗", ex);

        var text = File.ReadAllText(dir.File("app-20261124.log"));
        Assert.Contains("外側の失敗", text);
        Assert.Contains("System.IO.IOException: 内側の原因", text);
        Assert.Contains("System.InvalidOperationException: さらに内側", text);
    }

    [Fact]
    public void Log_Error_WritesAllDataEntries()
    {
        using var dir = new TempDir();
        var log = new FileLog(dir.Path, () => Fixed);
        var inner = new IOException("内側");
        inner.Data["cleanup"] = @"C:\x\.tndzip-00000001";
        var ex = new InvalidOperationException("外側", inner);
        ex.Data["7z"] = "ERROR: x";
        ex.Data["other"] = "値 2";

        log.Error("create", "失敗", ex);

        var text = File.ReadAllText(dir.File("app-20261124.log"));
        Assert.Contains("7z: ERROR: x", text);
        Assert.Contains("other: 値 2", text);
        Assert.Contains(@"cleanup: C:\x\.tndzip-00000001", text);
    }

    [Fact]
    public void Log_DeleteOlderThan()
    {
        using var dir = new TempDir();
        var log = new FileLog(dir.Path, () => Fixed);
        var old = dir.File($"app-{Fixed.AddDays(-40):yyyyMMdd}.log");
        var recent = dir.File($"app-{Fixed.AddDays(-5):yyyyMMdd}.log");
        File.WriteAllText(old, "x");
        File.WriteAllText(recent, "x");

        log.DeleteOlderThan(30);

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
    }

    [Fact]
    public void Log_ConcurrentWriters_LoseNoLines()
    {
        using var dir = new TempDir();
        var logs = Enumerable.Range(0, 8).Select(_ => new FileLog(dir.Path, () => Fixed)).ToList();
        var threads = Enumerable.Range(0, 8).Select(t => new Thread(() =>
        {
            for (var i = 0; i < 200; i++) logs[t].Info($"t{t}", $"line {i}");
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());

        var lines = File.ReadAllLines(dir.File("app-20261124.log"));
        Assert.Equal(1600, lines.Length);
        Assert.All(lines, l => Assert.Matches(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} \[INFO\] t\d: line \d+$", l));
    }

    [Fact]
    public void Log_UnwritableDirectory_DoesNotThrow()
    {
        using var dir = new TempDir();
        var blocker = dir.File("file.txt");
        File.WriteAllText(blocker, "x");
        var log = new FileLog(Path.Combine(blocker, "sub"), () => Fixed);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 5; i++) log.Info("a", "b");
        sw.Stop();
        log.Error("a", "b", new Exception("e"));
        log.DeleteOlderThan(30);

        Assert.True(sw.ElapsedMilliseconds <= 500, $"Info x5 took {sw.ElapsedMilliseconds}ms");
    }
}
