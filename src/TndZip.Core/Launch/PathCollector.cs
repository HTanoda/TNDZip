using System.Diagnostics;
using System.IO.Pipes;
using System.Text;

namespace TndZip.Core.Launch;

/// <summary>
/// 複数の起動を 1 つの窓に集める。最初のプロセスが主になり、後から来たプロセスは自分のパスを主へ送って終わる。
/// 送る側は、主が全パスを <see cref="PathReceived"/> に渡し終えた応答 (1 バイト) を受け取ったときだけ成功とする。
/// </summary>
public sealed class PathCollector : IDisposable
{
    private const byte Ack = 1;
    private static readonly TimeSpan AckTimeout = TimeSpan.FromSeconds(5);

    private readonly string _channelName;
    // 所有権 (WaitOne / ReleaseMutex) は使わない。作れたか (createdNew) だけで主を決め、Dispose で放す。
    // 理由: ReleaseMutex は取ったスレッドでしか呼べず、TryBecomePrimary と Stop は別のスレッドから呼ばれうる。
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private readonly AsyncLocal<bool> _inLoop = new();
    private Task? _loop;
    private bool _stopped;

    private PathCollector(string channelName, Mutex mutex)
    {
        _channelName = channelName;
        _mutex = mutex;
    }

    /// <summary>
    /// 背景のスレッドで呼ばれる。受け手は UI のスレッドを同期で待たない (<c>BeginInvoke</c> / <c>Post</c> を使う)。
    /// 理由: UI のスレッドが <see cref="Stop"/> を呼ぶと、互いに待って固まる。
    /// </summary>
    public event Action<string>? PathReceived;

    public static string DefaultChannelName() =>
        "TNDZip.create." + Process.GetCurrentProcess().SessionId;

    public static PathCollector? TryBecomePrimary(string channelName)
    {
        var mutex = new Mutex(false, @"Local\" + channelName, out var createdNew);
        if (createdNew) return new PathCollector(channelName, mutex);
        mutex.Dispose();
        return null;
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_stopped || _loop != null) return;
            _loop = Task.Run(() => AcceptLoopAsync(_cts.Token));
        }
    }

    public void Stop()
    {
        Task? loop;
        lock (_gate)
        {
            if (_stopped) return;
            _stopped = true;
            loop = _loop;
        }
        _cts.Cancel();
        // 受け手の中から呼ばれたときは待たない (自分自身の終わりを待って固まるため)。待ちには上限を付ける。
        if (loop != null && !_inLoop.Value)
        {
            try { loop.Wait(TimeSpan.FromSeconds(2)); } catch (AggregateException) { }
        }
        _mutex.Dispose();
    }

    public void Dispose() => Stop();

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        _inLoop.Value = true;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try { await ServeOneAsync(ct); }
                catch (OperationCanceledException) { } // Stop、または 1 接続の読みが時間切れ
                catch (IOException) { await Task.Delay(50); } // 続けて起きても CPU を回し続けない
            }
        }
        catch
        {
            // 想定外の例外: 受け付けをやめ、ミューテックスを放して、次のプロセスが主になれるようにする。
            _cts.Cancel();
            _mutex.Dispose();
        }
    }

    private async Task ServeOneAsync(CancellationToken ct)
    {
        await using var server = new NamedPipeServerStream(_channelName, PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await server.WaitForConnectionAsync(ct);
        // 遅い相手が受け付けを止めないよう、1 接続の読みには上限を付ける。
        using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        readCts.CancelAfter(AckTimeout);
        using var reader = new StreamReader(server, new UTF8Encoding(false), false, 1024, leaveOpen: true);
        var lines = new List<string>();
        while (true)
        {
            var line = await reader.ReadLineAsync(readCts.Token);
            if (line == null) return; // 終わりの印 (空行) が無いまま切れた: 配らず、応答もしない
            if (line.Length == 0) break;
            lines.Add(line);
        }
        // 全部読み切ってから配り、配り終えてから応答する。「応答したのに配っていない」を作らない。
        foreach (var l in lines)
        {
            try { PathReceived?.Invoke(l); } catch { /* 受け手の失敗で受け付けを止めない */ }
        }
        await server.WriteAsync(new[] { Ack }, CancellationToken.None);
        await server.FlushAsync(CancellationToken.None);
#pragma warning disable CA1416 // このアプリは Windows 専用
        server.WaitForPipeDrain(); // 相手が読む前に閉じて応答を失わない
#pragma warning restore CA1416
    }

    /// <summary>
    /// 主へパスを送る。主が全部を受け取った応答があったときだけ true。
    /// timeout まで接続をやり直し、つながらない・応答が無いときは false (呼ぶ側が自分で窓を開く)。
    /// </summary>
    public static bool SendToPrimary(string channelName, IReadOnlyList<string> paths, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            var left = timeout - sw.Elapsed;
            if (left <= TimeSpan.Zero) return false;
            try
            {
                using var client = new NamedPipeClientStream(".", channelName, PipeDirection.InOut,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                client.Connect((int)Math.Min(left.TotalMilliseconds, 200));
                return SendAndAwaitAck(client, paths);
            }
            catch (TimeoutException) { }
            catch (IOException) { }
            Thread.Sleep(20);
        }
    }

    // つながったあとの失敗は、主が配った可能性があるので、やり直さずに false を返す (パスが 2 つの窓に出るだけで、失われない)。
    private static bool SendAndAwaitAck(NamedPipeClientStream client, IReadOnlyList<string> paths)
    {
        try
        {
            using (var writer = new StreamWriter(client, new UTF8Encoding(false), 1024, leaveOpen: true))
            {
                foreach (var p in paths) writer.WriteLine(p);
                writer.WriteLine(); // 終わりの印
            }
            using var cts = new CancellationTokenSource(AckTimeout);
            var buf = new byte[1];
            return client.ReadAsync(buf, 0, 1, cts.Token).GetAwaiter().GetResult() == 1 && buf[0] == Ack;
        }
        catch (IOException) { return false; }
        catch (OperationCanceledException) { return false; }
        catch (ObjectDisposedException) { return false; }
    }
}
