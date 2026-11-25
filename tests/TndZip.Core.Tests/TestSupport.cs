using TndZip.Core.Logging;
using TndZip.Core.SevenZip;
using TndZip.Core.Ui;

namespace TndZip.Core.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(), "TndZipTests", Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (IOException) { }
    }
}

public static class TestSupport
{
    public static SevenZipRunner Runner() =>
        new(System.IO.Path.Combine(AppContext.BaseDirectory, "7zip", "7z.exe"));
}

/// <summary>Records what the view model asked for; touches no clipboard, dialog or Explorer. Post runs at once.</summary>
public sealed class FakeUi : IUiServices
{
    public List<string> Secrets { get; } = [];
    public List<string> Texts { get; } = [];
    public List<string> Revealed { get; } = [];
    public List<string> OpenedFolders { get; } = [];
    public string? SavePathResult { get; set; }
    public string? ArchiveResult { get; set; }
    public IReadOnlyList<string>? FilesResult { get; set; }

    public void CopySecret(string text) => Secrets.Add(text);
    public void CopyText(string text) => Texts.Add(text);
    public string? PickSavePath(string suggestedPath) => SavePathResult;
    public string? PickFolder(string initialFolder) => null;
    public string? PickArchive() => ArchiveResult;
    public IReadOnlyList<string>? PickFiles() => FilesResult;
    public void RevealFile(string path) => Revealed.Add(path);
    public void OpenFolder(string path) => OpenedFolders.Add(path);
    public bool Defer { get; set; }
    public List<Action> Queued { get; } = [];
    public void Flush()
    {
        Defer = false;
        foreach (var a in Queued.ToArray()) a();
        Queued.Clear();
    }

    public void Post(Action action)
    {
        if (Defer) lock (Queued) Queued.Add(action);
        else action();
    }
}

public sealed class FakeLog : IAppLog
{
    readonly object gate = new();
    readonly List<string> infos = [];
    readonly List<string> errors = [];

    public string Directory => @"C:\fake\logs";
    public void Info(string module, string message) { lock (gate) infos.Add(module + ": " + message); }
    public void Error(string module, string message, Exception? ex = null)
    {
        lock (gate) errors.Add(module + ": " + message + (ex is null ? "" : " " + ex.Message));
    }

    public IReadOnlyList<string> Infos { get { lock (gate) return [.. infos]; } }
    public IReadOnlyList<string> Errors { get { lock (gate) return [.. errors]; } }
    public IEnumerable<string> All => Infos.Concat(Errors);
}

/// <summary>Cancels the source on the first progress report, so a test cancels while the work is really running.</summary>
public sealed class CancelOnProgress(CancellationTokenSource cts) : IProgress<int>
{
    public void Report(int value) => cts.Cancel();
}

/// <summary>Wraps the real runner and always reports progress once before it runs, so a test never depends on 7-Zip printing a percentage.</summary>
public sealed class ReportingRunner(ISevenZipRunner inner) : ISevenZipRunner
{
    int reports;
    public int Reports => Volatile.Read(ref reports);

    public Task<SevenZipResult> RunAsync(IReadOnlyList<string> args, string? stdinLine,
        IProgress<int>? progress, CancellationToken ct)
    {
        if (progress is not null)
        {
            progress.Report(50);
            Interlocked.Increment(ref reports);
        }
        return inner.RunAsync(args, stdinLine, progress, ct);
    }
}

/// <summary>After a 7-Zip call, keeps one file open for a while, the way antivirus does with a file that was just written.</summary>
public sealed class HoldingRunner(ISevenZipRunner inner, Func<IReadOnlyList<string>, string?> pick, FileShare share, TimeSpan hold)
    : ISevenZipRunner, IDisposable
{
    FileStream? held;
    public bool HeldOnce { get; private set; }

    /// <summary>The first file that an "x" call wrote under its -o folder.</summary>
    public static string? FirstExtractedFile(IReadOnlyList<string> args) =>
        args[0] == "x"
            ? Directory.EnumerateFiles(args.First(a => a.StartsWith("-o"))[2..], "*", SearchOption.AllDirectories).First()
            : null;

    /// <summary>The archive that an "a" call wrote.</summary>
    public static string? BuiltArchive(IReadOnlyList<string> args) =>
        args[0] == "a" ? args.First(a => a.EndsWith(".zip") && File.Exists(a)) : null;

    public async Task<SevenZipResult> RunAsync(IReadOnlyList<string> args, string? stdinLine,
        IProgress<int>? progress, CancellationToken ct)
    {
        var r = await inner.RunAsync(args, stdinLine, progress, ct);
        if (!HeldOnce && pick(args) is { } path)
        {
            held = new FileStream(path, FileMode.Open, FileAccess.Read, share);
            HeldOnce = true;
            if (hold != Timeout.InfiniteTimeSpan) _ = Task.Delay(hold).ContinueWith(_ => held.Dispose());
        }
        return r;
    }

    public void Dispose() => held?.Dispose();
}

public sealed class RecordingRunner(ISevenZipRunner inner) : ISevenZipRunner
{
    public List<(IReadOnlyList<string> Args, string? StdinLine)> Calls { get; } = [];

    public Task<SevenZipResult> RunAsync(IReadOnlyList<string> args, string? stdinLine,
        IProgress<int>? progress, CancellationToken ct)
    {
        Calls.Add((args, stdinLine));
        return inner.RunAsync(args, stdinLine, progress, ct);
    }
}
