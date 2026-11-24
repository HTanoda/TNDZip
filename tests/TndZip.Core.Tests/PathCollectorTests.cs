using System.Collections.Concurrent;
using TndZip.Core.Launch;

namespace TndZip.Core.Tests;

public class PathCollectorTests
{
    private static string NewChannel() => "TNDZipTest." + Guid.NewGuid().ToString("N");

    private static void WaitFor(Func<bool> cond, int timeoutMs = 10000)
    {
        var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!cond() && DateTime.UtcNow < end) Thread.Sleep(10);
    }

    [Fact]
    public void DefaultChannelName_HasSessionSuffix()
    {
        Assert.StartsWith("TNDZip.create.", PathCollector.DefaultChannelName());
    }

    [Fact]
    public void SecondInstance_IsNotPrimary()
    {
        var name = NewChannel();
        using var first = PathCollector.TryBecomePrimary(name);
        Assert.NotNull(first);
        Assert.Null(PathCollector.TryBecomePrimary(name));
    }

    [Fact]
    public void Send_DeliversAllPaths_InOrder()
    {
        var name = NewChannel();
        using var primary = PathCollector.TryBecomePrimary(name)!;
        var got = new ConcurrentQueue<string>();
        primary.PathReceived += got.Enqueue;
        primary.Start();
        string[] paths = [@"C:\テスト\資料 一.txt", @"C:\work dir\b.txt", @"D:\あ い\う.docx"];

        Assert.True(PathCollector.SendToPrimary(name, paths, TimeSpan.FromSeconds(5)));
        WaitFor(() => got.Count >= 3);

        Assert.Equal(paths, got.ToArray());
    }

    [Fact]
    public void Send_FromManyThreads_LosesNothing()
    {
        var name = NewChannel();
        using var primary = PathCollector.TryBecomePrimary(name)!;
        var got = new ConcurrentBag<string>();
        primary.PathReceived += got.Add;
        primary.Start();

        var expected = Enumerable.Range(0, 20).Select(i => $@"C:\t\file{i}.txt").ToList();
        var results = new ConcurrentBag<bool>();
        var threads = expected.Select(p => new Thread(() =>
            results.Add(PathCollector.SendToPrimary(name, [p], TimeSpan.FromSeconds(10))))).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        WaitFor(() => got.Count >= 20);

        Assert.All(results, Assert.True);
        Assert.Equal(expected.OrderBy(x => x), got.OrderBy(x => x));
    }

    [Fact]
    public async Task Send_BeforeStart_WaitsAndDelivers()
    {
        var name = NewChannel();
        using var primary = PathCollector.TryBecomePrimary(name)!;
        var got = new ConcurrentQueue<string>();
        primary.PathReceived += got.Enqueue;
        var starter = Task.Run(() => { Thread.Sleep(500); primary.Start(); });

        var ok = PathCollector.SendToPrimary(name, [@"C:\t\a.txt"], TimeSpan.FromSeconds(5));
        await starter;
        WaitFor(() => got.Count >= 1);

        Assert.True(ok);
        Assert.Equal([@"C:\t\a.txt"], got.ToArray());
    }

    [Fact]
    public void Stop_ThenSend_ReturnsFalse()
    {
        var name = NewChannel();
        var primary = PathCollector.TryBecomePrimary(name)!;
        primary.Start();
        primary.Stop();

        Assert.False(PathCollector.SendToPrimary(name, [@"C:\t\a.txt"], TimeSpan.FromSeconds(0.5)));
    }

    [Fact]
    public void Stop_ReleasesPrimary_AndCanBeCalledTwice()
    {
        var name = NewChannel();
        var primary = PathCollector.TryBecomePrimary(name)!;
        primary.Start();
        primary.Stop();
        primary.Stop();

        using var next = PathCollector.TryBecomePrimary(name);
        Assert.NotNull(next);
    }

    [Fact]
    public void Send_DuringStop_NeverLosesAPath()
    {
        var name = NewChannel();
        var primary = PathCollector.TryBecomePrimary(name)!;
        var got = new ConcurrentBag<string>();
        primary.PathReceived += p => { Thread.Sleep(1); got.Add(p); };
        primary.Start();

        var acked = new ConcurrentBag<string>();
        var sender = new Thread(() =>
        {
            for (var i = 0; i < 500; i++)
            {
                var p = $@"C:\t\file{i}.txt";
                if (!PathCollector.SendToPrimary(name, [p], TimeSpan.FromSeconds(0.3))) break;
                acked.Add(p);
            }
        });
        sender.Start();
        WaitFor(() => acked.Count >= 5);
        primary.Stop();
        sender.Join();

        Assert.True(acked.Count >= 5, "応答を受けたパスが 5 個に達しなかった");
        var received = got.ToHashSet();
        foreach (var p in acked) Assert.Contains(p, received);
    }

    [Fact]
    public async Task Stop_FromInsideHandler_DoesNotHang()
    {
        var name = NewChannel();
        var primary = PathCollector.TryBecomePrimary(name)!;
        long stopMs = -1;
        primary.PathReceived += _ =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            primary.Stop();
            stopMs = sw.ElapsedMilliseconds;
        };
        primary.Start();

        var send = Task.Run(() => PathCollector.SendToPrimary(name, [@"C:\t\a.txt"], TimeSpan.FromSeconds(3)));
        Assert.Same(send, await Task.WhenAny(send, Task.Delay(TimeSpan.FromSeconds(5))));
        Assert.InRange(Volatile.Read(ref stopMs), 0, 1000);

        using var next = PathCollector.TryBecomePrimary(name);
        Assert.NotNull(next);
    }

    [Fact]
    public async Task Stop_FromAnotherThread_ReleasesPrimary()
    {
        var name = NewChannel();
        var primary = PathCollector.TryBecomePrimary(name)!;
        primary.Start();
        await Task.Run(primary.Stop);

        using var next = PathCollector.TryBecomePrimary(name);
        Assert.NotNull(next);
    }
}
