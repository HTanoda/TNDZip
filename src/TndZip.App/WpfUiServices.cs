using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using TndZip.Core;
using TndZip.Core.Ui;

namespace TndZip.App;

public sealed class WpfUiServices(Dispatcher dispatcher) : IUiServices
{
    // The window the user is in, so a dialog opened from the second or third window belongs to that window.
    static Window? Owner =>
        Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;

    // Post, not Invoke: the callers include a background thread that the UI thread may be waiting to stop.
    public void Post(Action action) => dispatcher.BeginInvoke(action);

    public void CopySecret(string text)
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text);
        // Keep the password out of the clipboard history, the cloud clipboard and clipboard monitors.
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream());
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
        SetClipboard(() => Clipboard.SetDataObject(data, true));
    }

    public void CopyText(string text) => SetClipboard(() => Clipboard.SetDataObject(text, true));

    static void SetClipboard(Action set)
    {
        try { set(); }
        catch (COMException)
        {
            throw new UserFacingException("クリップボードにコピーできませんでした。ほかのアプリがクリップボードを使っています。少し待って、もう一度押してください。");
        }
    }

    public string? PickSavePath(string suggestedPath)
    {
        var ext = Path.GetExtension(suggestedPath);
        var dialog = new SaveFileDialog
        {
            FileName = Path.GetFileName(suggestedPath),
            InitialDirectory = Path.GetDirectoryName(suggestedPath),
            DefaultExt = ext,
            AddExtension = true,
            OverwritePrompt = false, // an existing name gets " (2)" when the archive is made, so nothing is overwritten
            Filter = ext.Equals(".7z", StringComparison.OrdinalIgnoreCase) ? "7z 書庫 (*.7z)|*.7z" : "ZIP 書庫 (*.zip)|*.zip",
        };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public string? PickFolder(string initialFolder)
    {
        var dialog = new OpenFolderDialog { InitialDirectory = initialFolder, Title = "展開先のフォルダーを選んでください" };
        return dialog.ShowDialog(Owner) == true ? dialog.FolderName : null;
    }

    public string? PickArchive()
    {
        var dialog = new OpenFileDialog
        {
            Title = "展開する書庫を選んでください",
            Filter = "書庫|*.zip;*.7z;*.rar;*.tar;*.gz;*.tgz;*.bz2;*.xz;*.lzh;*.cab|すべてのファイル|*.*",
        };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public IReadOnlyList<string>? PickFiles()
    {
        var dialog = new OpenFileDialog { Title = "圧縮するファイルを選んでください", Multiselect = true };
        return dialog.ShowDialog(Owner) == true ? dialog.FileNames : null;
    }

    public void RevealFile(string path) => StartExplorer("/select,\"" + path + "\"");

    public void OpenFolder(string path) => StartExplorer("\"" + path + "\"");

    // One quoted argument as a string: explorer splits "/select,a,b" at the comma, and a Windows file name cannot contain a quote.
    static void StartExplorer(string arguments)
    {
        using var _ = Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = false, Arguments = arguments });
    }

    /// <summary>Opens a license file with the default app: the first of the given places (relative to the app's folder) that is there.</summary>
    public static void OpenLicense(params string[] relatives) => OpenBundled("ライセンスのファイルが見つかりません。", relatives);

    /// <summary>Opens the illustrated guide (README.html next to the exe) in the default browser.</summary>
    public static void OpenGuide() => OpenBundled("使い方のファイルが見つかりません。", "README.html");

    static void OpenBundled(string missing, params string[] relatives)
    {
        foreach (var relative in relatives)
        {
            var path = Path.Combine(AppContext.BaseDirectory, relative);
            try
            {
                File.GetAttributes(path);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
                return;
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { continue; }
            // No app for this kind of file, or the start was refused. Left unhandled, this would close every window.
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                throw new UserFacingException($"ファイルを開けませんでした。エクスプローラーから開いてください: {path}", e);
            }
        }
        throw new UserFacingException(missing);
    }
}
