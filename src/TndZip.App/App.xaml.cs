using System.Windows;
using System.Windows.Threading;
using TndZip.Core;
using TndZip.Core.Logging;

namespace TndZip.App;

public partial class App : Application
{
    readonly IAppLog log;

    public App(IAppLog log)
    {
        this.log = log;
        InitializeComponent();
        DispatcherUnhandledException += OnDispatcherUnhandled;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandled;
    }

    void OnDispatcherUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        // A failure the user can act on (clipboard busy, license file missing) is told and the app keeps running.
        if (e.Exception is UserFacingException ufe)
        {
            log.Error("App", ufe.Message, ufe);
            MessageBox.Show(ufe.Message, "TNDZip", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        ReportFatal(e.Exception);
        Shutdown(1);
    }

    void OnDomainUnhandled(object sender, UnhandledExceptionEventArgs e)
    {
        ReportFatal(e.ExceptionObject as Exception);
        Environment.Exit(1);
    }

    void ReportFatal(Exception? ex)
    {
        log.Error("App", "処理できなかった例外", ex);
        MessageBox.Show($"予期しないエラーが発生しました。詳細はログ ({log.Directory}) を確認してください。",
            "TNDZip", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
