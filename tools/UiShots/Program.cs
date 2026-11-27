using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TndZip.App;
using TndZip.Core.Create;
using TndZip.Core.Extract;
using TndZip.Core.Logging;
using TndZip.Core.SevenZip;
using TndZip.Core.Ui;

namespace UiShots;

// Isolation rules (checked first; one broken rule ends the run with code 3 before anything is drawn):
//  - a plain Application (never the App subclass), no PathCollector, fake IUiServices and IAppLog;
//  - every window is placed at -20000,-20000 with ShowActivated=false and ShowInTaskbar=false, and is never activated, focused or shown modally;
//  - data is only made-up files in a temp folder, deleted at the end.
static class Program
{
    const int Isolated = 3;
    const double Off = -20000;

    // Captured on the main thread first: Dispatcher.CurrentDispatcher on another thread would make a new dispatcher there.
    static readonly Dispatcher MainDispatcher = Dispatcher.CurrentDispatcher;
    static string shotsDir = "";
    static readonly List<string> saved = [];

    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect32 rect);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Rect32 rect);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [StructLayout(LayoutKind.Sequential)] struct Rect32 { public int Left, Top, Right, Bottom; }

    sealed class FakeUi : IUiServices
    {
        public void CopySecret(string text) { }
        public void CopyText(string text) { }
        public string? PickSavePath(string suggestedPath) => null;
        public string? PickFolder(string initialFolder) => null;
        public string? PickArchive() => null;
        public IReadOnlyList<string>? PickFiles() => null;
        public void RevealFile(string path) { }
        public void OpenFolder(string path) { }
        public void Post(Action action)
        {
            if (MainDispatcher.CheckAccess()) action(); else MainDispatcher.BeginInvoke(action);
        }
    }

    sealed class FakeLog : IAppLog
    {
        public string Directory => FileLog.DefaultDirectory();
        public void Info(string module, string message) { }
        public void Error(string module, string message, Exception? ex = null) { }
    }

    [STAThread]
    static int Main(string[] args)
    {
        shotsDir = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(FindRoot(), ".superpowers", "shots");
        Directory.CreateDirectory(shotsDir);

        var logDirBefore = Directory.GetLastWriteTimeUtc(FileLog.DefaultDirectory());

        // Closing one shot window must not end the application (the default stops it when the last window closes).
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
#pragma warning disable WPF0001
        app.ThemeMode = ThemeMode.Light; // same as App.xaml: the app is light only
#pragma warning restore WPF0001
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/TndZip;component/AppResources.xaml"),
        });
        if (Application.Current.GetType() != typeof(Application)) return Fail("Application is not the plain class");
        // Every theme key the windows name must resolve: a DynamicResource that does not is silently drawn as nothing.
        string[] themeKeys =
        [
            "SolidBackgroundFillColorBaseBrush", "CardBackgroundFillColorDefaultBrush", "CardStrokeColorDefaultBrush",
            "SurfaceStrokeColorDefaultBrush", "SubtleFillColorSecondaryBrush", "SubtleFillColorTertiaryBrush",
            "TextFillColorPrimaryBrush", "TextFillColorSecondaryBrush", "AccentTextFillColorPrimaryBrush",
            "AccentFillColorDefaultBrush", "TextOnAccentFillColorPrimaryBrush",
            "SystemFillColorSuccessBrush", "SystemFillColorCautionBrush", "SystemFillColorCautionBackgroundBrush",
            "SystemFillColorCriticalBrush", "SystemFillColorCriticalBackgroundBrush", "ControlStrongStrokeColorDisabledBrush",
            "DefaultControlFocusVisualStyle", "AccentButtonStyle",
        ];
        var missing = themeKeys.Where(k => app.TryFindResource(k) is null).ToList();
        if (missing.Count > 0) return Fail("theme resources not found: " + string.Join(", ", missing));
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

        // A second argument is the data folder, for pictures whose paths must not show the temp folder's user name.
        // It is deleted at the end, so it must not exist yet.
        var root = args.Length > 1 ? Path.GetFullPath(args[1]) : Path.Combine(Path.GetTempPath(), "TndZipShots", Guid.NewGuid().ToString("N"));
        if (Directory.Exists(root) || File.Exists(root)) return Fail("the data folder already exists: " + root);
        Directory.CreateDirectory(root);
        try
        {
            var ui = new FakeUi();
            var log = new FakeLog();
            var runner = new SevenZipRunner(SevenZipLocator.Find());
            var job = new CreateJob(runner);

            var docs = Path.Combine(root, "docs");
            Directory.CreateDirectory(docs);
            string Fake(string rel, long size)
            {
                var p = Path.Combine(docs, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(p)!);
                using var fs = File.Create(p);
                fs.SetLength(size);
                return p;
            }
            var f1 = Fake("sample-estimate.xlsx", 48 * 1024);
            var f2 = Fake("仕様メモ.docx", 1_300_000);
            var dir = Path.Combine(docs, "図面");
            Fake(@"図面\plan-a.txt", 2048);
            string[] three = [f1, f2, dir];

            CreateViewModel NewVm(bool real = false) => new(real ? job : new CreateJob(runner), ui, log);

            // 1 create-empty
            var vm = NewVm();
            var w = ShowCreate(vm);
            Shoot(w, "create-empty");
            CloseCreate(w, vm);

            // 2 create-items
            vm = NewVm();
            vm.AddPaths(three);
            vm.GenerateCommand.Execute(null);
            w = ShowCreate(vm);
            Shoot(w, "create-items");
            var passwordText = (TextBox)w.FindName("PasswordText");
            Console.WriteLine("  theme TextBox clear button: " +
                (passwordText.Template.FindName("DeleteButton", passwordText) is UIElement clear ? "found, " + clear.Visibility : "not found"));

            // create-drop-overlay: what a drag over the window shows (set directly; nothing is dragged here)
            ((UIElement)w.FindName("DropOverlay")).Visibility = Visibility.Visible;
            Shoot(w, "create-drop-overlay");
            ((UIElement)w.FindName("DropOverlay")).Visibility = Visibility.Collapsed;

            // create-password-masked: the eye is struck through and the field shows dots
            // (generated again first: the masked box only follows password changes made while the window exists)
            vm.GenerateCommand.Execute(null);
            vm.PasswordVisible = false;
            Shoot(w, "create-password-masked");
            vm.PasswordVisible = true;

            // 3 create-working (extra)
            vm.Stage = CreateStage.Working;
            vm.ProgressPercent = 42;
            Shoot(w, "create-working");
            vm.Stage = CreateStage.Input;
            CloseCreate(w, vm);

            // 4 create-compat-warning
            vm = NewVm();
            vm.AddPaths(three);
            vm.GenerateCommand.Execute(null);
            vm.Preset = ArchivePreset.ZipCompatible;
            w = ShowCreate(vm);
            Shoot(w, "create-compat-warning");
            CloseCreate(w, vm);

            // 5 create-password-error (Japanese characters are not allowed)
            vm = NewVm();
            vm.AddPaths(three);
            vm.Password = "パスワード２０２６";
            vm.PasswordVisible = true;
            w = ShowCreate(vm);
            Shoot(w, "create-password-error");
            CloseCreate(w, vm);

            // 6 create-hide-names: the strong ZIP is chosen and a password is in, so the hide-names check shows under its card
            vm = NewVm();
            vm.AddPaths(three);
            vm.GenerateCommand.Execute(null);
            vm.HideNames = true;
            w = ShowCreate(vm);
            Shoot(w, "create-hide-names");
            CloseCreate(w, vm);

            // create-no-password: two cards, the hint in the heading, no hide-names check
            vm = NewVm();
            vm.AddPaths(three);
            w = ShowCreate(vm);
            Shoot(w, "create-no-password");
            CloseCreate(w, vm);

            // create-sevenzip: 7z chosen, no hide-names check
            vm = NewVm();
            vm.AddPaths(three);
            vm.GenerateCommand.Execute(null);
            vm.Preset = ArchivePreset.SevenZip;
            w = ShowCreate(vm);
            Shoot(w, "create-sevenzip");
            CloseCreate(w, vm);

            // create-small-screen: the window is capped at 440 dip, so the two columns scroll and the bottom band stays in view
            vm = NewVm();
            vm.AddPaths(three);
            vm.GenerateCommand.Execute(null);
            vm.HideNames = true;
            w = ShowCreate(vm, 440);
            Shoot(w, "create-small-screen");
            CloseCreate(w, vm);

            // create-many-files: the list scrolls by itself and the window stays inside the work area
            vm = NewVm();
            vm.AddPaths(Enumerable.Range(1, 30).Select(i => Fake($"many\\sample-file-{i:00}.txt", 1000 + i)));
            vm.GenerateCommand.Execute(null);
            w = ShowCreate(vm);
            Shoot(w, "create-many-files");
            if (w.ActualHeight > SystemParameters.WorkArea.Height) return Fail($"create-many-files is taller than the work area ({w.ActualHeight})");
            CloseCreate(w, vm);

            // about (the window is opened with Show here, never ShowDialog)
            var about = new AboutWindow();
            Isolate(about);
            Shoot(about, "about");
            about.Close();

            // create-no-output (extra): the destination could not be decided
            vm = NewVm();
            vm.AddPaths(three);
            vm.GenerateCommand.Execute(null);
            vm.OutputPath = "";
            w = ShowCreate(vm);
            Shoot(w, "create-no-output");
            CloseCreate(w, vm);

            // create-name-error: a typed name that cannot be a file name; the reason takes the line above the box
            vm = NewVm();
            vm.AddPaths(three);
            vm.GenerateCommand.Execute(null);
            vm.OutputName = "送付/11月分";
            w = ShowCreate(vm);
            Shoot(w, "create-name-error");
            CloseCreate(w, vm);

            // 7 create-done (real job on the made-up files)
            vm = NewVm(real: true);
            vm.AddPaths(three);
            vm.GenerateCommand.Execute(null);
            w = ShowCreate(vm);
            Await(vm.CreateCommand.ExecuteAsync(null));
            if (vm.Stage != CreateStage.Done) return Fail("create did not finish: " + vm.ErrorMessage);
            Shoot(w, "create-done");

            // create-done-copied: the pressed button says so (the click goes to the fake services, not to the clipboard)
            ((Button)w.FindName("CopyPasswordButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Shoot(w, "create-done-copied");
            CloseCreate(w, vm);

            // create-done-compat: no yellow box, the guide is a row of its own
            vm = NewVm(real: true);
            vm.AddPaths(three);
            vm.GenerateCommand.Execute(null);
            vm.Preset = ArchivePreset.ZipCompatible;
            w = ShowCreate(vm);
            Await(vm.CreateCommand.ExecuteAsync(null));
            if (vm.Stage != CreateStage.Done) return Fail("create (compatible) did not finish: " + vm.ErrorMessage);
            Shoot(w, "create-done-compat");
            CloseCreate(w, vm);

            // create-done-no-password: no password row, the box says there is no password
            vm = NewVm(real: true);
            vm.AddPaths(three);
            w = ShowCreate(vm);
            Await(vm.CreateCommand.ExecuteAsync(null));
            if (vm.Stage != CreateStage.Done) return Fail("create (no password) did not finish: " + vm.ErrorMessage);
            Shoot(w, "create-done-no-password");
            CloseCreate(w, vm);

            // 8 create-failed (an input vanished before the job started)
            var gone = Fake("gone-soon.txt", 100);
            vm = NewVm(real: true);
            vm.AddPaths([f1, gone]);
            vm.GenerateCommand.Execute(null);
            w = ShowCreate(vm);
            File.Delete(gone);
            Await(vm.CreateCommand.ExecuteAsync(null));
            if (vm.Stage != CreateStage.Failed) return Fail("create did not fail");
            Shoot(w, "create-failed");
            CloseCreate(w, vm);

            // Extract: make an encrypted archive first (real job, made-up password).
            var secret = TndZip.Core.Passwords.PasswordRules.Generate();
            var archive = Path.Combine(root, "sample-send.zip");
            Await(job.RunAsync(new CreateOptions([f1, f2, dir], archive, ArchivePreset.ZipAes256, secret, false), null, CancellationToken.None));
            var dest = Path.Combine(root, "out");
            Directory.CreateDirectory(dest);

            ExtractViewModel NewEvm() => new(new ExtractJob(runner), ui, log, archive, dest);

            // 9 extract-password
            var evm = NewEvm();
            var ew = ShowExtract(evm);
            Await(evm.StartAsync());
            if (evm.Stage != ExtractStage.NeedPassword) return Fail("extract did not ask for a password");
            Shoot(ew, "extract-password");
            ew.Close();

            // 10 extract-wrong-password
            evm = NewEvm();
            ew = ShowExtract(evm);
            Await(evm.StartAsync());
            ((PasswordBox)ew.FindName("PasswordInput")).Password = "wrong-password-1";
            Await(evm.SubmitPasswordCommand.ExecuteAsync(null));
            if (evm.Stage != ExtractStage.NeedPassword || evm.PasswordError is null) return Fail("wrong password was not reported");
            Shoot(ew, "extract-wrong-password");
            ew.Close();

            // 11 extract-done
            evm = NewEvm();
            ew = ShowExtract(evm);
            Await(evm.StartAsync());
            ((PasswordBox)ew.FindName("PasswordInput")).Password = secret;
            Await(evm.SubmitPasswordCommand.ExecuteAsync(null));
            if (evm.Stage != ExtractStage.Done) return Fail("extract did not finish: " + evm.ErrorMessage);
            Shoot(ew, "extract-done");
            ew.Close();

            // 12 extract-done-inner: a ZIP made with "hide file names" (a ZIP in a ZIP); the done screen says the inner one was extracted too
            var hidden = Path.Combine(root, "sample-hidden.zip");
            Await(job.RunAsync(new CreateOptions([f1, f2, dir], hidden, ArchivePreset.ZipAes256, secret, true), null, CancellationToken.None));
            evm = new ExtractViewModel(new ExtractJob(runner), ui, log, hidden, dest);
            ew = ShowExtract(evm);
            Await(evm.StartAsync());
            ((PasswordBox)ew.FindName("PasswordInput")).Password = secret;
            Await(evm.SubmitPasswordCommand.ExecuteAsync(null));
            if (evm.Stage != ExtractStage.Done) return Fail("extract of the ZIP in a ZIP did not finish: " + evm.ErrorMessage);
            Shoot(ew, "extract-done-inner");
            ew.Close();
        }
        catch (IsolationException e)
        {
            Console.Error.WriteLine("isolation broken: " + e.Message);
            return Isolated;
        }
        finally
        {
            try { Directory.Delete(root, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine("could not delete the data folder, delete it by hand: " + root);
            }
        }

        if (Directory.GetLastWriteTimeUtc(FileLog.DefaultDirectory()) != logDirBefore)
        {
            Console.Error.WriteLine("isolation broken: the log folder changed");
            return Isolated;
        }
        Console.WriteLine($"saved {saved.Count} shots to {shotsDir}");
        foreach (var s in saved) Console.WriteLine("  " + s);
        return 0;
    }

    sealed class IsolationException(string message) : Exception(message);

    static int Fail(string message)
    {
        Console.Error.WriteLine("failed: " + message);
        return 1;
    }

    static CreateWindow ShowCreate(CreateViewModel vm, double? maxHeight = null)
    {
        var w = new CreateWindow(vm);
        if (maxHeight is { } m) w.MaxHeight = m; // the window sets its own cap in its constructor; this replaces it before it is shown
        Isolate(w);
        return w;
    }

    static ExtractWindow ShowExtract(ExtractViewModel vm)
    {
        var w = new ExtractWindow(vm);
        Isolate(w);
        return w;
    }

    static void CloseCreate(Window w, CreateViewModel vm)
    {
        vm.Stage = CreateStage.Input;
        w.Close();
    }

    // Rules are checked before Show (properties) and right after it (where the window really is).
    static void Isolate(Window w)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = Off;
        w.Top = Off;
        w.ShowActivated = false;
        w.ShowInTaskbar = false;
        if (w.Left != Off || w.Top != Off || w.ShowActivated || w.ShowInTaskbar || Application.Current.GetType() != typeof(Application))
            throw new IsolationException("window properties");
        w.Show();
        Flush();
        var hwnd = new WindowInteropHelper(w).Handle;
        if (!GetWindowRect(hwnd, out var r) || r.Right > -1000 || r.Bottom > -1000)
        {
            var detail = $"vis={w.Visibility} loaded={w.IsLoaded} dispatcherShutdown={w.Dispatcher.HasShutdownStarted} visible={w.IsVisible} source={PresentationSource.FromVisual(w) != null} hwnd={hwnd} rect={r.Left},{r.Top},{r.Right},{r.Bottom} Left={w.Left} Top={w.Top}";
            w.Close();
            throw new IsolationException("window is not off screen: " + detail);
        }
        if (w.IsActive || GetForegroundWindow() == hwnd)
        {
            w.Close();
            throw new IsolationException("window became active");
        }
    }

    static void Flush()
    {
        var d = Dispatcher.CurrentDispatcher;
        d.Invoke(DispatcherPriority.Background, () => { });
        d.Invoke(DispatcherPriority.ContextIdle, () => { });
    }

    static void Await(Task task)
    {
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

    // Lets animations (the Fluent Expander opens with one) finish before a shot.
    static void Settle(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    static void Shoot(Window w, string name)
    {
        Settle(600);
        Flush();
        w.UpdateLayout();
        Flush();
        var dpi = VisualTreeHelper.GetDpi(w);
        // Window.ActualHeight includes the title bar, which this render does not draw; size the picture by the content instead.
        var content = (FrameworkElement)w.Content;
        GetClientRect(new WindowInteropHelper(w).Handle, out var client);
        Console.WriteLine($"  {name}: window {w.ActualWidth:0}x{w.ActualHeight:0} dip, content {content.ActualWidth:0}x{content.ActualHeight:0} dip, client {client.Right}x{client.Bottom} px (dpi {dpi.DpiScaleX})");
        // The picture is the client area: the content plus its margin (the window's own padding), on the theme's base color.
        var m = content.Margin;
        var dipW = content.ActualWidth + m.Left + m.Right;
        var dipH = content.ActualHeight + m.Top + m.Bottom;
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(dipW * dpi.DpiScaleX), (int)Math.Ceiling(dipH * dpi.DpiScaleY),
            96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        // The window's own backdrop (Mica) is drawn by the system, not by WPF, so a plain render is transparent.
        var back = w.TryFindResource("SolidBackgroundFillColorBaseBrush") as Brush ?? Brushes.White;
        var scene = new DrawingVisual();
        using (var dc = scene.RenderOpen())
        {
            dc.DrawRectangle(back, null, new Rect(0, 0, dipW, dipH));
            // The view box is the whole client area (a visual brush's absolute space already has the content at its margin offset),
            // so what the content draws out into its margin (the scroll bar) is in the picture too.
            var brush = new VisualBrush(content)
            {
                Stretch = Stretch.None,
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, dipW, dipH),
            };
            dc.DrawRectangle(brush, null, new Rect(0, 0, dipW, dipH));
        }
        bmp.Render(scene);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        var path = Path.Combine(shotsDir, name + ".png");
        using (var fs = File.Create(path)) encoder.Save(fs);
        saved.Add(path);
    }

    static string FindRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.GetFiles(d.FullName, "TndZip.slnx").Length > 0) return d.FullName;
        throw new InvalidOperationException("TndZip.slnx not found above " + AppContext.BaseDirectory);
    }
}
