using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media.Imaging;

namespace TndZip.App;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        // The ico holds several sizes; the largest one is scaled down, which stays sharp (the default frame would be stretched).
        var frames = BitmapDecoder.Create(new Uri("pack://application:,,,/TndZip;component/Assets/app.ico"),
            BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
        AppIcon.Source = frames.OrderByDescending(f => f.PixelWidth).First();
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = v is null ? "" : $"バージョン {v.Major}.{v.Minor}.{v.Build}";
        var sevenZip = ReadSevenZipVersion();
        if (sevenZip is null) SevenZipVersionText.Visibility = Visibility.Collapsed;
        else SevenZipVersionText.Text = "同梱している 7-Zip の版: " + sevenZip;
    }

    // First line of 7zip\VERSION.txt, e.g. "7-Zip 26.06". Unreadable means the line is simply not shown.
    static string? ReadSevenZipVersion()
    {
        try
        {
            var line = File.ReadLines(Path.Combine(AppContext.BaseDirectory, @"7zip\VERSION.txt")).FirstOrDefault()?.Trim();
            return string.IsNullOrEmpty(line) ? null : line;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The installed copy, or the one next to 7z.exe during development.
    void OnOpenLicense(object sender, RoutedEventArgs e) => WpfUiServices.OpenLicense(@"licenses\7-Zip-License.txt", @"7zip\License.txt");

    void OnOpenGuide(object sender, RoutedEventArgs e) => WpfUiServices.OpenGuide();

    void OnOpenAppLicense(object sender, RoutedEventArgs e) => WpfUiServices.OpenLicense(@"licenses\TNDZip-License.txt");
}
