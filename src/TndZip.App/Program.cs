using System.Reflection;
using System.Runtime.CompilerServices;
using TndZip.Core;
using TndZip.Core.Create;
using TndZip.Core.Extract;
using TndZip.Core.Launch;
using TndZip.Core.Logging;
using TndZip.Core.SevenZip;
using TndZip.Core.Ui;

namespace TndZip.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try { return Start(args); }
        catch (Exception e)
        {
            // Anything unexpected before the app exists: log if the log can be written, tell the user, exit 1.
            var dir = FileLog.DefaultDirectory();
            try { new FileLog(dir).Error("Program", "起動中の想定外の例外", e); } catch { /* the message below still goes out */ }
            ShowError($"予期しないエラーが発生しました。詳細はログ ({dir}) を確認してください。");
            return 1;
        }
    }

    static int Start(string[] args)
    {
        // Nothing here may touch a WPF type: the second launch of a multi-select must exit before WPF loads.
        LaunchRequest request;
        try { request = LaunchArgs.Parse(args); }
        catch (UserFacingException e)
        {
            ShowError(e.Message);
            return 2;
        }

        PathCollector? collector = null;
        if (request.Verb == LaunchVerb.Create)
        {
            var channel = PathCollector.DefaultChannelName();
            collector = PathCollector.TryBecomePrimary(channel);
            // A later launch hands its paths to the first window and ends. With no paths there is nothing to hand over, so it opens its own window.
            if (collector is null && request.Paths.Count > 0
                && PathCollector.SendToPrimary(channel, request.Paths, TimeSpan.FromSeconds(5)))
                return 0;
        }

        var log = new FileLog(FileLog.DefaultDirectory());
        log.DeleteOlderThan(30);
        // The version with the commit: a log from another PC must tell which build wrote it.
        log.Info("Program", "起動しました: TNDZip " + (typeof(Program).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "(版が不明)"));
        return RunApp(request, collector, log);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void ShowError(string message) =>
        System.Windows.MessageBox.Show(message, "TNDZip", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int RunApp(LaunchRequest request, PathCollector? collector, IAppLog log)
    {
        var app = new App(log);
        var ui = new WpfUiServices(app.Dispatcher);
        string sevenZip;
        try { sevenZip = SevenZipLocator.Find(); }
        catch (UserFacingException e)
        {
            log.Error("Program", e.Message, e);
            ShowError(e.Message);
            return 1;
        }
        var runner = new SevenZipRunner(sevenZip);

        System.Windows.Window window;
        switch (request.Verb)
        {
            case LaunchVerb.Create:
                window = OpenCreate(request, collector, ui, runner, log);
                break;
            default:
                var archive = Path.GetFullPath(request.Paths[0]);
                var parent = Path.GetDirectoryName(archive)!;
                if (request.Verb == LaunchVerb.ExtractTo)
                {
                    var picked = ui.PickFolder(parent);
                    if (picked is null) return 0;
                    parent = picked;
                }
                window = OpenExtract(archive, parent, ui, runner, log);
                break;
        }
        return app.Run(window);
    }

    static CreateWindow OpenCreate(LaunchRequest request, PathCollector? collector, WpfUiServices ui,
        ISevenZipRunner runner, IAppLog log)
    {
        var vm = new CreateViewModel(new CreateJob(runner), ui, log);
        var window = new CreateWindow(vm);
        if (collector is not null)
        {
            // PathReceived runs on a background thread; AddPaths only posts to the UI thread.
            collector.PathReceived += p => vm.AddPaths([p]);
            vm.LeftInput += collector.Stop;
            window.Closed += (_, _) => collector.Stop();
            collector.Start();
        }
        // Paths that arrive once this window has left the input stage (a late right-click, a drop on the progress or result screen) open a new window.
        // The new window has no PathCollector; it lives in this process.
        vm.PathsRejected += paths =>
        {
            try
            {
                var next = OpenCreate(new LaunchRequest(LaunchVerb.Create, paths), null, ui, runner, log);
                PlaceBeside(next, window);
                next.Show();
            }
            catch (Exception e)
            {
                // The model only logs a failing handler; without this the user's files would vanish without a word.
                // Tell the user first: a failing log must not keep the message away.
                var names = (paths ?? []).Select(Path.GetFileName).ToList();
                var shown = string.Join("、", names.Take(10));
                if (names.Count > 10) shown += $"、ほか {names.Count - 10} 個";
                ShowError("次のファイルを追加できませんでした。もう一度、右クリックか、窓へのドロップで追加してください。\n" + shown);
                log.Error("Program", "遅れて届いたパスの新しい窓を開けませんでした", e);
            }
        };
        vm.ExtractRequested += archive =>
        {
            var w = OpenExtract(archive, Path.GetDirectoryName(Path.GetFullPath(archive))!, ui, runner, log);
            w.Show();
        };
        if (request.Paths.Count > 0) vm.AddPaths(request.Paths);
        return window;
    }

    // A new window opens 32 px down and right of the one it came from, so the user can see that a window was added; it is kept inside the work area.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void PlaceBeside(System.Windows.Window next, System.Windows.Window origin)
    {
        var work = System.Windows.SystemParameters.WorkArea;
        var width = origin.ActualWidth > 0 ? origin.ActualWidth : next.Width;
        var height = origin.ActualHeight > 0 ? origin.ActualHeight : 600;
        var left = Math.Min(origin.Left + 32, work.Right - width);
        var top = Math.Min(origin.Top + 32, work.Bottom - height);
        next.WindowStartupLocation = System.Windows.WindowStartupLocation.Manual;
        next.Left = Math.Max(left, work.Left);
        next.Top = Math.Max(top, work.Top);
    }

    static ExtractWindow OpenExtract(string archive, string destinationParent, WpfUiServices ui,
        ISevenZipRunner runner, IAppLog log)
    {
        var vm = new ExtractViewModel(new ExtractJob(runner), ui, log, archive, destinationParent);
        var window = new ExtractWindow(vm);
        window.Loaded += async (_, _) => await vm.StartAsync();
        return window;
    }
}
