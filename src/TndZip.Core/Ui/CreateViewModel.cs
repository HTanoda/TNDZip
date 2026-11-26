using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TndZip.Core.Advice;
using TndZip.Core.Create;
using TndZip.Core.Logging;
using TndZip.Core.Passwords;

namespace TndZip.Core.Ui;

public enum CreateStage { Input, Working, Done, Failed }

/// <summary>Bytes is null for a folder (its size is not walked).</summary>
public sealed record InputItem(string Path, string Name, string SizeText, long? Bytes = null);

public partial class CreateViewModel : ObservableObject
{
    const string Module = nameof(CreateViewModel);

    readonly CreateJob job;
    readonly IUiServices ui;
    readonly IAppLog log;
    CancellationTokenSource? cts;
    bool outputChosen;
    bool syncingOutput;
    bool leftInputRaised;
    string archivePath = "";
    string createdPassword = "";
    ArchivePreset createdPreset;
    bool createdHideNames;

    public CreateViewModel(CreateJob job, IUiServices ui, IAppLog log)
    {
        this.job = job;
        this.ui = ui;
        this.log = log;
        Items.CollectionChanged += (_, _) =>
        {
            RefreshOutput();
            CreateCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(ItemsSummary));
            OnPropertyChanged(nameof(CreateBlockedReason));
        };
    }

    public ObservableCollection<InputItem> Items { get; } = [];

    /// <summary>Raised once, the first time the stage leaves Input (the caller stops collecting paths).</summary>
    public event Action? LeftInput;
    public event Action<string>? ExtractRequested;

    /// <summary>Paths that arrived after the stage left Input (verified to exist); the app opens a new window for them.</summary>
    public event Action<IReadOnlyList<string>>? PathsRejected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanHideNames), nameof(CreateLabel), nameof(OutputExtension))]
    ArchivePreset preset = ArchivePreset.ZipAes256;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPassword), nameof(CanHideNames), nameof(Strength), nameof(PasswordError),
        nameof(ShowCompatibleCard), nameof(ShowRecommended), nameof(PresetHint),
        nameof(AesTitle), nameof(AesDescription), nameof(SevenTitle), nameof(SevenDescription), nameof(CreateBlockedReason))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand), nameof(CopyPasswordCommand))]
    string password = "";

    [ObservableProperty] bool passwordVisible;

    [ObservableProperty] bool hideNames;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CreateBlockedReason), nameof(HasOutput), nameof(OutputNameError))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    string outputPath = "";

    /// <summary>The archive's name without its extension, as typed in the box. A usable name moves OutputPath within its folder;
    /// an unusable one leaves OutputPath where it was and blocks Create (OutputNameError).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CreateBlockedReason), nameof(OutputNameError))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    string outputName = "";

    public string OutputExtension => PresetArgs.Extension(Preset);

    /// <summary>False while no destination is decided (no inputs, or the default could not be worked out): there is no folder to name a file in.</summary>
    public bool HasOutput => OutputPath.Length > 0;

    public string? OutputNameError =>
        !HasOutput ? null
        : string.IsNullOrWhiteSpace(OutputName) ? "ファイル名を入力してください。"
        : OutputName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "ファイル名に使えない文字があります (\\ / : * ? \" < > |)。"
        : null;

    partial void OnOutputPathChanged(string value)
    {
        if (syncingOutput) return;
        syncingOutput = true;
        OutputName = value.Length == 0 ? "" : Path.GetFileNameWithoutExtension(value);
        syncingOutput = false;
    }

    partial void OnOutputNameChanged(string value)
    {
        if (syncingOutput || OutputNameError is not null || !HasOutput) return;
        var name = value.Trim();
        // "report.zip" typed in full is taken as it is, not made "report.zip.zip".
        if (!name.EndsWith(OutputExtension, StringComparison.OrdinalIgnoreCase) || name.Length == OutputExtension.Length)
            name += OutputExtension;
        outputChosen = true; // a typed name is a choice, like one made in the dialog: later inputs do not rename it
        syncingOutput = true;
        OutputPath = Path.Combine(Path.GetDirectoryName(OutputPath)!, name);
        syncingOutput = false;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand), nameof(CopyPasswordCommand))]
    CreateStage stage = CreateStage.Input;

    [ObservableProperty] int progressPercent;

    // The done screen: the archive's name (heading and "send" row), the verification line, whether there is a password to pass on, and the yellow box.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResultTitle))]
    string resultName = "";
    [ObservableProperty] string resultMessage = "";
    [ObservableProperty] bool resultHasPassword;
    [ObservableProperty] string resultCautionTitle = "";
    [ObservableProperty] string resultCautionBody = "";
    [ObservableProperty] string errorMessage = "";

    public string ResultTitle => ResultName + " を作成しました";

    /// <summary>"30 個・29.8 KB". With a folder in the list only the count is shown, because a folder's size is not walked.</summary>
    public string ItemsSummary =>
        Items.Count == 0 ? ""
        : Items.All(i => i.Bytes is not null) ? $"{Items.Count} 個・{SizeText(Items.Sum(i => i.Bytes!.Value))}"
        : $"{Items.Count} 個";

    public string CreateLabel => Preset == ArchivePreset.SevenZip ? "7z を作成" : "ZIP を作成";

    /// <summary>Why Create cannot run, for its tooltip (same conditions as CanCreate); null while it can.</summary>
    public string? CreateBlockedReason =>
        Items.Count == 0 ? "圧縮するファイルを追加してください。"
        : !PasswordRules.IsAllowed(Password) ? "パスワードに使えない文字があります。"
        : OutputPath.Length == 0 ? "保存先を選んでください。"
        : OutputNameError;

    public bool HasPassword => Password.Length > 0;
    public bool CanHideNames => HasPassword && Preset == ArchivePreset.ZipAes256;

    // Card texts for the "archive kind" cards. The compatible card only exists with a password, so its texts do not depend on it.
    public string AesTitle => AdviceText.CardTitle(ArchivePreset.ZipAes256, HasPassword);
    public string AesDescription => AdviceText.CardDescription(ArchivePreset.ZipAes256, HasPassword);
    public string CompatTitle => AdviceText.CardTitle(ArchivePreset.ZipCompatible, true);
    public string CompatDescription => AdviceText.CardDescription(ArchivePreset.ZipCompatible, true);
    public string CompatWarning => AdviceText.CardWarning(ArchivePreset.ZipCompatible, true) ?? "";
    public string SevenTitle => AdviceText.CardTitle(ArchivePreset.SevenZip, HasPassword);
    public string SevenDescription => AdviceText.CardDescription(ArchivePreset.SevenZip, HasPassword);
    public bool ShowCompatibleCard => HasPassword;
    public bool ShowRecommended => HasPassword;
    public string PresetHint => HasPassword ? "" : AdviceText.NoPasswordHint;
    public PasswordStrength Strength => PasswordRules.Strength(Password);

    public string? PasswordError =>
        !PasswordRules.IsAllowed(Password) ? "半角の英数字と記号だけが使えます。"
        : Password.Length is > 0 and < 8 ? "短いパスワードは解析されます。"
        : null;

    partial void OnPasswordChanged(string value)
    {
        // Without a password both ZIP kinds make the same plain ZIP, and the compatible card is gone.
        if (value.Length == 0 && Preset == ArchivePreset.ZipCompatible) Preset = ArchivePreset.ZipAes256;
        DropHideNamesIfUnavailable();
    }

    partial void OnPresetChanged(ArchivePreset value)
    {
        DropHideNamesIfUnavailable();
        if (outputChosen && OutputPath.Length > 0)
            OutputPath = Path.ChangeExtension(OutputPath, PresetArgs.Extension(value));
        else
            RefreshOutput();
    }

    void DropHideNamesIfUnavailable()
    {
        if (!CanHideNames) HideNames = false;
    }

    /// <summary>Safe to call from any thread; the work runs through ui.Post and is not waited for.</summary>
    public void AddPaths(IEnumerable<string> paths)
    {
        var copy = paths.ToList();
        ui.Post(() => AddOnUiThread(copy));
    }

    void AddOnUiThread(List<string> paths)
    {
        var accepting = Stage == CreateStage.Input;
        var rejected = new List<string>();
        foreach (var p in paths)
        {
            try
            {
                var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
                if (accepting && Items.Any(i => string.Equals(i.Path, full, StringComparison.OrdinalIgnoreCase))) continue;
                var attrs = File.GetAttributes(full);
                if (!accepting) { rejected.Add(full); continue; }
                long? bytes = attrs.HasFlag(FileAttributes.Directory) ? null : new FileInfo(full).Length;
                Items.Add(new InputItem(full, System.IO.Path.GetFileName(full), bytes is { } b ? SizeText(b) : "フォルダー", bytes));
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                log.Info(Module, "見つからない入力を追加しませんでした: " + System.IO.Path.GetFileName(p));
            }
            catch (Exception e)
            {
                // A drop must never take the window down; the item is skipped and the reason is logged.
                log.Error(Module, "入力を追加できませんでした: " + System.IO.Path.GetFileName(p), e);
            }
        }
        if (rejected.Count > 0) RaisePathsRejected(rejected);
    }

    // Paths that arrive once Create has started are not lost: the app opens a new window for them.
    void RaisePathsRejected(List<string> rejected)
    {
        var handler = PathsRejected;
        if (handler is null)
        {
            log.Info(Module, $"作成中に届いたパスを受け取る先がありません: {rejected.Count} 個 ({string.Join(", ", rejected)})");
            return;
        }
        try { handler(rejected); }
        catch (Exception e) { log.Error(Module, $"作成中に届いたパスを渡せませんでした: {rejected.Count} 個 ({string.Join(", ", rejected)})", e); }
    }

    static string SizeText(long bytes) => bytes switch
    {
        < 1024 => bytes.ToString(CultureInfo.InvariantCulture) + " B",
        < 1024 * 1024 => (bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB",
        < 1024L * 1024 * 1024 => (bytes / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB",
        _ => (bytes / 1073741824.0).ToString("0.#", CultureInfo.InvariantCulture) + " GB",
    };

    void RefreshOutput()
    {
        if (outputChosen) return;
        if (Items.Count == 0) { OutputPath = ""; return; }
        try
        {
            OutputPath = OutputNaming.MakeUnique(
                OutputNaming.DefaultArchivePath([.. Items.Select(i => i.Path)], Preset));
        }
        catch (Exception e)
        {
            // An input that vanished or an unreachable folder: no default, so Create stays disabled.
            log.Error(Module, "保存先の名前を決められませんでした", e);
            OutputPath = "";
        }
    }

    [RelayCommand]
    void RemoveItem(InputItem item)
    {
        if (Stage == CreateStage.Input) Items.Remove(item);
    }

    [RelayCommand]
    void Generate()
    {
        Password = PasswordRules.Generate();
        PasswordVisible = true;
    }

    [RelayCommand]
    void ChangeOutput()
    {
        var picked = ui.PickSavePath(OutputPath);
        if (picked is null) return;
        outputChosen = true;
        OutputPath = picked;
    }

    bool CanCreate() =>
        Stage == CreateStage.Input && Items.Count > 0 && OutputPath.Length > 0 && OutputNameError is null && PasswordRules.IsAllowed(Password);

    [RelayCommand(CanExecute = nameof(CanCreate))]
    async Task CreateAsync()
    {
        var pw = Password;
        var hide = HideNames && CanHideNames;
        var method = Preset;
        var inputs = Items.Select(i => i.Path).ToList();
        var output = OutputPath;

        using var source = cts = new CancellationTokenSource();
        Stage = CreateStage.Working;
        ProgressPercent = 0;
        ErrorMessage = "";
        if (!leftInputRaised)
        {
            leftInputRaised = true;
            try { LeftInput?.Invoke(); }
            catch (Exception e) { log.Error(Module, "入力の受け付けを止められませんでした", e); } // creating goes on
        }

        var watch = Stopwatch.StartNew();
        log.Info(Module, $"作成を始めます: 方式={method} 入力={inputs.Count} 個 パスワード={(pw.Length > 0 ? "あり" : "なし")} ファイル名を隠す={hide}");
        try
        {
            var progress = new ActionProgress<int>(p => ui.Post(() => { if (Stage == CreateStage.Working) ProgressPercent = p; }));
            var result = await job.RunAsync(new CreateOptions(inputs, output, method, pw, hide), progress, source.Token);

            ResultName = System.IO.Path.GetFileName(result.ArchivePath);
            ResultMessage = pw.Length > 0
                ? $"このパスワードで {result.FileCount} 個すべて開けることを確認済みです。"
                : $"{result.FileCount} 個すべて開けることを確認済みです。";
            ResultHasPassword = pw.Length > 0;
            var caution = AdviceText.ResultCaution(method, pw.Length > 0);
            ResultCautionTitle = caution?.Title ?? "";
            ResultCautionBody = caution?.Body ?? "";
            archivePath = result.ArchivePath;
            createdPassword = pw;
            createdPreset = method;
            createdHideNames = hide;
            ProgressPercent = 100;
            Stage = CreateStage.Done;
            log.Info(Module, $"作成できました: {result.ArchivePath} ({result.FileCount} 個、{watch.ElapsedMilliseconds} ms)");
        }
        catch (OperationCanceledException oce) when (source.IsCancellationRequested)
        {
            if (oce.Data["cleanup"] is string left) log.Error("create", "一時フォルダーを消せませんでした: " + left);
            Stage = CreateStage.Input;
            log.Info(Module, $"作成を取り消しました ({watch.ElapsedMilliseconds} ms)");
        }
        catch (Exception ex)
        {
            ErrorMessage = UiErrors.Describe(log, Module, "書庫の作成", ex);
            Stage = CreateStage.Failed;
        }
        finally
        {
            cts = null;
        }
    }

    [RelayCommand]
    void Cancel() => cts?.Cancel();

    // Once Done, what is copied is what the archive was made with, even if the fields were edited since.
    string PasswordForCopy => Stage == CreateStage.Done ? createdPassword : Password;

    bool CanCopyPassword() => PasswordForCopy.Length > 0;

    [RelayCommand(CanExecute = nameof(CanCopyPassword))]
    void CopyPassword() => ui.CopySecret(PasswordForCopy);

    [RelayCommand]
    void CopyGuide()
    {
        var done = Stage == CreateStage.Done;
        ui.CopyText(done
            ? AdviceText.RecipientGuide(createdPreset, createdPassword.Length > 0, createdHideNames)
            : AdviceText.RecipientGuide(Preset, HasPassword, HideNames));
    }

    [RelayCommand]
    void Reveal()
    {
        if (archivePath.Length > 0) ui.RevealFile(archivePath);
    }

    [RelayCommand]
    void BackToInput()
    {
        if (Stage != CreateStage.Failed) return;
        ErrorMessage = "";
        ProgressPercent = 0;
        Stage = CreateStage.Input;
    }

    [RelayCommand]
    void PickFiles()
    {
        if (ui.PickFiles() is { } picked) AddPaths(picked);
    }

    [RelayCommand]
    void PickArchive()
    {
        var picked = ui.PickArchive();
        if (picked is not null) ExtractRequested?.Invoke(picked);
    }
}
