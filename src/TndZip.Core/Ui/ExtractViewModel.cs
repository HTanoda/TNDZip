using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TndZip.Core.Extract;
using TndZip.Core.Logging;

namespace TndZip.Core.Ui;

public enum ExtractStage { Probing, NeedPassword, Working, Done, Failed }

public partial class ExtractViewModel : ObservableObject
{
    const string Module = nameof(ExtractViewModel);

    readonly ExtractJob job;
    readonly IUiServices ui;
    readonly IAppLog log;
    readonly string archivePath;
    readonly string destinationParent;
    CancellationTokenSource? cts;
    bool started;

    public ExtractViewModel(ExtractJob job, IUiServices ui, IAppLog log, string archivePath, string destinationParent)
    {
        this.job = job;
        this.ui = ui;
        this.log = log;
        this.archivePath = archivePath;
        this.destinationParent = destinationParent;
        ArchiveName = Path.GetFileName(archivePath);
    }

    public string ArchiveName { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitPasswordCommand))]
    ExtractStage stage = ExtractStage.Probing;
    [ObservableProperty] string password = "";
    [ObservableProperty] string? passwordError;
    [ObservableProperty] int progressPercent;
    [ObservableProperty] string resultMessage = "";
    [ObservableProperty] string folderName = "";
    [ObservableProperty] string folderPath = "";
    [ObservableProperty] string errorMessage = "";

    public async Task StartAsync()
    {
        if (started) return;
        started = true;
        using var source = cts = new CancellationTokenSource();
        log.Info(Module, "展開を始めます: " + ArchiveName);
        try
        {
            var need = await job.ProbeAsync(archivePath, source.Token);
            if (need == PasswordNeed.Needed)
            {
                Stage = ExtractStage.NeedPassword;
                return;
            }
            await ExtractAsync("", source.Token);
        }
        catch (Exception ex)
        {
            Fail(ex, source);
        }
        finally
        {
            cts = null;
        }
    }

    bool CanSubmitPassword() => Stage == ExtractStage.NeedPassword;

    [RelayCommand(CanExecute = nameof(CanSubmitPassword))]
    async Task SubmitPasswordAsync()
    {
        if (Stage != ExtractStage.NeedPassword) return; // ExecuteAsync does not check CanExecute
        // Passwords from other people's archives are not restricted, but a line break cannot be sent on one stdin line.
        if (Password.Length == 0) { PasswordError = "パスワードを入力してください。"; return; }
        if (Password.Contains('\r') || Password.Contains('\n')) { PasswordError = "パスワードに改行は使えません。"; return; }
        PasswordError = null;

        using var source = cts = new CancellationTokenSource();
        try
        {
            await ExtractAsync(Password, source.Token);
        }
        catch (WrongPasswordException ex)
        {
            Stage = ExtractStage.NeedPassword;
            PasswordError = ex.Message;
            log.Info(Module, "パスワードが違いました");
        }
        catch (Exception ex)
        {
            Fail(ex, source);
        }
        finally
        {
            cts = null;
        }
    }

    async Task ExtractAsync(string pw, CancellationToken ct)
    {
        Stage = ExtractStage.Working;
        ProgressPercent = 0;
        var watch = Stopwatch.StartNew();
        var progress = new ActionProgress<int>(p => ui.Post(() => { if (Stage == ExtractStage.Working) ProgressPercent = p; }));
        var result = await job.RunAsync(archivePath, destinationParent, pw, progress, ct);
        FolderPath = result.FolderPath;
        FolderName = Path.GetFileName(result.FolderPath);
        // Two lines: on one, the window's width breaks the second sentence in the middle of a word.
        ResultMessage = string.Join("\n", new[]
        {
            result.FileCount is { } n ? $"{n} 個のファイルを保存しました。" : "",
            result.UnpackedInner ? "中の ZIP も続けて展開しました。" : "",
        }.Where(line => line.Length > 0));
        ProgressPercent = 100;
        Stage = ExtractStage.Done;
        log.Info(Module, $"展開できました: {result.FolderPath} ({watch.ElapsedMilliseconds} ms{(result.UnpackedInner ? "、中の ZIP も展開" : "")})");
    }

    void Fail(Exception ex, CancellationTokenSource source)
    {
        if (ex is OperationCanceledException && source.IsCancellationRequested)
        {
            if (ex.Data["cleanup"] is string left) log.Error("extract", "一時フォルダーを消せませんでした: " + left);
            ErrorMessage = "展開を取り消しました。";
            log.Info(Module, "展開を取り消しました");
        }
        else
        {
            ErrorMessage = UiErrors.Describe(log, Module, "展開", ex);
        }
        // An extraction that stopped halfway leaves its folder under the real name; it must not pass for a complete one.
        if (ex.Data["cleanup"] is string partial)
            ErrorMessage += $" 途中まで展開したフォルダーを消せませんでした。手で削除してください: {partial}";
        Stage = ExtractStage.Failed;
    }

    [RelayCommand]
    void Cancel() => cts?.Cancel();

    [RelayCommand]
    void OpenFolder()
    {
        if (FolderPath.Length > 0) ui.OpenFolder(FolderPath);
    }
}
