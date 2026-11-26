using System.Security.Cryptography;
using TndZip.Core.Advice;
using TndZip.Core.Create;
using TndZip.Core.Passwords;
using TndZip.Core.Ui;

namespace TndZip.Core.Tests;

public sealed class CreateViewModelTests : IDisposable
{
    readonly TempDir dir = new();
    readonly FakeUi ui = new();
    readonly FakeLog log = new();
    readonly CreateViewModel vm;

    public CreateViewModelTests() =>
        vm = new CreateViewModel(new CreateJob(TestSupport.Runner()), ui, log);

    public void Dispose() => dir.Dispose();

    string MakeFile(string name, string content = "sample body")
    {
        var path = dir.File(name);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void AddPaths_SetsDefaultOutput_NextToFirstInput()
    {
        var f = MakeFile("report.txt");
        vm.AddPaths([f]);
        Assert.Equal(dir.File("report.zip"), vm.OutputPath);
        Assert.Equal("report.txt", Assert.Single(vm.Items).Name);
    }

    [Fact]
    public void AddPaths_IgnoresDuplicates()
    {
        var f = MakeFile("report.txt");
        vm.AddPaths([f]);
        vm.AddPaths([f, f.ToUpperInvariant()]);
        Assert.Single(vm.Items);
    }

    [Fact]
    public void AddPaths_SkipsMissingPath_AndLogsIt()
    {
        vm.AddPaths([dir.File("gone.txt")]);
        Assert.Empty(vm.Items);
        Assert.Equal("", vm.OutputPath);
        Assert.Contains(log.Infos, m => m.Contains("gone.txt"));
    }

    [Fact]
    public void AddPaths_FolderShowsFolderText()
    {
        var sub = dir.File("docs");
        Directory.CreateDirectory(sub);
        vm.AddPaths([sub]);
        Assert.Equal("フォルダー", vm.Items[0].SizeText);
        Assert.Equal(dir.File("docs.zip"), vm.OutputPath);
    }

    [Fact]
    public void PresetChange_UpdatesCardsAndExtension()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.Password = "Abcd-1234-efgh";
        vm.HideNames = true;
        Assert.True(vm.CanHideNames);

        vm.Preset = ArchivePreset.SevenZip;

        Assert.EndsWith(".7z", vm.OutputPath);
        Assert.Equal("7z (AES-256、ファイル名も隠す)", vm.SevenTitle);
        Assert.False(vm.CanHideNames);
        Assert.False(vm.HideNames);
    }

    [Fact]
    public void CompatibleCard_IsShownOnlyWithPassword()
    {
        Assert.False(vm.ShowCompatibleCard);
        Assert.False(vm.ShowRecommended);
        vm.Password = "Abcd-1234-efgh";
        Assert.True(vm.ShowCompatibleCard);
        Assert.True(vm.ShowRecommended);
        vm.Password = "";
        Assert.False(vm.ShowCompatibleCard);
        Assert.False(vm.ShowRecommended);
    }

    [Fact]
    public void ClearingPassword_WhileCompatible_SwitchesToAes256()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.Password = "Abcd-1234-efgh";
        vm.Preset = ArchivePreset.ZipCompatible;

        vm.Password = "";
        Assert.Equal(ArchivePreset.ZipAes256, vm.Preset);
        Assert.EndsWith(".zip", vm.OutputPath);

        vm.Password = "Abcd-1234-efgh";
        Assert.Equal(ArchivePreset.ZipAes256, vm.Preset);
    }

    [Fact]
    public void ClearingPassword_WhileSevenZip_KeepsSevenZip()
    {
        vm.Password = "Abcd-1234-efgh";
        vm.Preset = ArchivePreset.SevenZip;
        vm.Password = "";
        Assert.Equal(ArchivePreset.SevenZip, vm.Preset);
    }

    [Fact]
    public void CardTexts_FollowPassword()
    {
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.Equal("ZIP", vm.AesTitle);
        Assert.Equal("パスワードなし。どのパソコンでも開けます。", vm.AesDescription);
        Assert.Equal("7z", vm.SevenTitle);
        Assert.Equal("パスワードなし。サイズが小さくなります。相手側に 7-Zip などが必要です。", vm.SevenDescription);
        Assert.Equal(AdviceText.NoPasswordHint, vm.PresetHint);

        vm.Password = "Abcd-1234-efgh";

        Assert.Equal("強い暗号の ZIP (AES-256)", vm.AesTitle);
        Assert.Equal("相手側に 7-Zip などの展開ソフトが必要です。", vm.AesDescription);
        Assert.Equal("7z (AES-256、ファイル名も隠す)", vm.SevenTitle);
        Assert.Equal("いちばん安全で、サイズも小さくなります。相手側に 7-Zip などが必要です。", vm.SevenDescription);
        Assert.Equal("", vm.PresetHint);
        Assert.Equal("どのパソコンでも開ける ZIP", vm.CompatTitle);
        Assert.Equal("暗号が弱く、解析されるおそれがあります。", vm.CompatWarning);
        foreach (var n in new[] { nameof(vm.AesTitle), nameof(vm.AesDescription), nameof(vm.SevenTitle), nameof(vm.SevenDescription),
                     nameof(vm.PresetHint), nameof(vm.ShowCompatibleCard), nameof(vm.ShowRecommended) })
            Assert.Contains(n, changed);
    }

    [Fact]
    public void PresetChange_AfterChangeOutput_KeepsChosenFolderAndName()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        var chosen = dir.File("custom.zip");
        ui.SavePathResult = chosen;
        vm.ChangeOutputCommand.Execute(null);
        vm.AddPaths([MakeFile("other.txt")]); // would re-derive the default name if the choice were lost
        vm.Preset = ArchivePreset.SevenZip;
        Assert.Equal(dir.File("custom.7z"), vm.OutputPath);
        Assert.Equal("custom", vm.OutputName);
    }

    [Fact]
    public void OutputName_FollowsTheDefault_WithoutTheExtension()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        Assert.Equal("report", vm.OutputName);
        Assert.Equal(".zip", vm.OutputExtension);
        Assert.True(vm.HasOutput);
        vm.Preset = ArchivePreset.SevenZip;
        Assert.Equal(".7z", vm.OutputExtension);
    }

    [Fact]
    public void OutputName_Typed_RenamesInTheSameFolder_AndIsKept()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.OutputName = "for-vendor";
        Assert.Equal(dir.File("for-vendor.zip"), vm.OutputPath);
        Assert.Equal("for-vendor", vm.OutputName);

        vm.AddPaths([MakeFile("other.txt")]); // would re-derive the default name if the typed one were lost
        vm.Preset = ArchivePreset.SevenZip;
        Assert.Equal(dir.File("for-vendor.7z"), vm.OutputPath);
        Assert.Equal("for-vendor", vm.OutputName);
    }

    // The extension typed with the name is not doubled, and spaces around the name do not reach the file.
    [Theory]
    [InlineData("for-vendor.zip", "for-vendor.zip")]
    [InlineData("for-vendor.ZIP", "for-vendor.ZIP")]
    [InlineData("  for-vendor ", "for-vendor.zip")]
    [InlineData("v1.2", "v1.2.zip")]
    [InlineData(".zip", ".zip.zip")]
    public void OutputName_Typed_GetsTheExtensionOnce(string typed, string expectedFile)
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.OutputName = typed;
        Assert.Equal(dir.File(expectedFile), vm.OutputPath);
        Assert.Equal(typed, vm.OutputName); // the box keeps what was typed
    }

    [Theory]
    [InlineData("", "ファイル名を入力してください。")]
    [InlineData("   ", "ファイル名を入力してください。")]
    [InlineData("a/b", "ファイル名に使えない文字があります (\\ / : * ? \" < > |)。")]
    [InlineData("a:b", "ファイル名に使えない文字があります (\\ / : * ? \" < > |)。")]
    [InlineData("..\\up", "ファイル名に使えない文字があります (\\ / : * ? \" < > |)。")]
    public void OutputName_Invalid_BlocksCreate_AndLeavesTheOutputWhereItWas(string typed, string expected)
    {
        vm.AddPaths([MakeFile("report.txt")]);
        Assert.True(vm.CreateCommand.CanExecute(null));

        vm.OutputName = typed;
        Assert.Equal(expected, vm.OutputNameError);
        Assert.Equal(expected, vm.CreateBlockedReason);
        Assert.False(vm.CreateCommand.CanExecute(null));
        Assert.Equal(dir.File("report.zip"), vm.OutputPath);

        vm.OutputName = "fixed";
        Assert.Null(vm.OutputNameError);
        Assert.True(vm.CreateCommand.CanExecute(null));
        Assert.Equal(dir.File("fixed.zip"), vm.OutputPath);
    }

    [Fact]
    public void OutputName_WithoutAnOutput_IsNotAnError()
    {
        Assert.False(vm.HasOutput);
        Assert.Null(vm.OutputNameError);
        Assert.Equal("圧縮するファイルを追加してください。", vm.CreateBlockedReason);
    }

    [Fact]
    public async Task Create_UsesTheTypedName()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.OutputName = "for-vendor";
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal(CreateStage.Done, vm.Stage);
        Assert.Equal("for-vendor.zip", vm.ResultName);
        Assert.True(File.Exists(dir.File("for-vendor.zip")));
        Assert.False(File.Exists(dir.File("report.zip")));
    }

    [Theory]
    [InlineData(ArchivePreset.ZipAes256, "Abcd-1234-efgh", true)]
    [InlineData(ArchivePreset.ZipAes256, "", false)]
    [InlineData(ArchivePreset.ZipCompatible, "Abcd-1234-efgh", false)]
    [InlineData(ArchivePreset.ZipCompatible, "", false)]
    [InlineData(ArchivePreset.SevenZip, "Abcd-1234-efgh", false)]
    [InlineData(ArchivePreset.SevenZip, "", false)]
    public void CanHideNames_OnlyForAes256WithPassword(ArchivePreset preset, string pw, bool expected)
    {
        vm.Preset = preset;
        vm.Password = pw;
        Assert.Equal(expected, vm.CanHideNames);
    }

    [Fact]
    public void StartsWithAes256() => Assert.Equal(ArchivePreset.ZipAes256, vm.Preset);

    [Fact]
    public void Password_Japanese_BlocksCreate()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.Password = "パスワード";
        Assert.Equal("半角の英数字と記号だけが使えます。", vm.PasswordError);
        Assert.False(vm.CreateCommand.CanExecute(null));
    }

    [Fact]
    public void Password_Short_WarnsButAllows()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.Password = "abc123";
        Assert.Equal("短いパスワードは解析されます。", vm.PasswordError);
        Assert.True(vm.CreateCommand.CanExecute(null));
    }

    [Fact]
    public void Create_NotAllowedWithoutItems()
    {
        Assert.False(vm.CreateCommand.CanExecute(null));
    }

    [Fact]
    public void Generate_FillsPassword_AndShowsIt()
    {
        vm.GenerateCommand.Execute(null);
        Assert.Matches("^[A-Za-z2-9]{4}(-[A-Za-z2-9]{4}){3}$", vm.Password);
        Assert.True(vm.PasswordVisible);
        Assert.True(PasswordRules.IsAllowed(vm.Password));
    }

    [Fact]
    public async Task Create_Success_ReachesDone()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.Password = "Abcd-1234-efgh";
        var left = 0;
        vm.LeftInput += () => left++;

        await vm.CreateCommand.ExecuteAsync(null);

        Assert.Equal(CreateStage.Done, vm.Stage);
        Assert.Equal("report.zip", vm.ResultName);
        Assert.Equal("report.zip を作成しました", vm.ResultTitle);
        Assert.Equal("このパスワードで 1 個すべて開けることを確認済みです。", vm.ResultMessage);
        Assert.True(vm.ResultHasPassword);
        Assert.Equal(AdviceText.ResultCaution(ArchivePreset.ZipAes256, true), (vm.ResultCautionTitle, vm.ResultCautionBody));
        Assert.True(File.Exists(dir.File("report.zip")));
        Assert.Equal(1, left);
    }

    [Fact]
    public async Task Create_Success_WithoutPassword_UsesShortMessage()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal("1 個すべて開けることを確認済みです。", vm.ResultMessage);
        Assert.False(vm.ResultHasPassword);
        Assert.Equal(("パスワードはかかっていません", ""), (vm.ResultCautionTitle, vm.ResultCautionBody));
    }

    // The compatible ZIP has no yellow box on the done screen (both texts empty), so the window shows the guide as a row of its own.
    [Fact]
    public async Task Create_Success_Compatible_HasNoCaution()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.Password = "Abcd-1234-efgh";
        vm.Preset = ArchivePreset.ZipCompatible;
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal(CreateStage.Done, vm.Stage);
        Assert.Equal(("", ""), (vm.ResultCautionTitle, vm.ResultCautionBody));
    }

    [Fact]
    public void ItemsSummary_CountAndTotal_OnlyCountWithAFolder()
    {
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Equal("", vm.ItemsSummary);

        vm.AddPaths([MakeFile("a.txt"), MakeFile("b.txt")]);
        var total = new FileInfo(dir.File("a.txt")).Length + new FileInfo(dir.File("b.txt")).Length;
        Assert.Equal($"2 個・{total} B", vm.ItemsSummary);
        Assert.Contains(nameof(vm.ItemsSummary), changed);

        var sub = dir.File("docs");
        Directory.CreateDirectory(sub);
        vm.AddPaths([sub]);
        Assert.Equal("3 個", vm.ItemsSummary);
    }

    [Fact]
    public void CreateLabel_NamesWhatIsMade()
    {
        Assert.Equal("ZIP を作成", vm.CreateLabel);
        vm.Preset = ArchivePreset.SevenZip;
        Assert.Equal("7z を作成", vm.CreateLabel);
    }

    // The tooltip's reason is there exactly while Create cannot run from the input screen.
    [Fact]
    public void CreateBlockedReason_FollowsCanCreate()
    {
        Assert.Equal("圧縮するファイルを追加してください。", vm.CreateBlockedReason);
        Assert.False(vm.CreateCommand.CanExecute(null));

        vm.AddPaths([MakeFile("report.txt")]);
        Assert.Null(vm.CreateBlockedReason);
        Assert.True(vm.CreateCommand.CanExecute(null));

        vm.Password = "パスワード";
        Assert.Equal("パスワードに使えない文字があります。", vm.CreateBlockedReason);
        Assert.False(vm.CreateCommand.CanExecute(null));

        vm.Password = "";
        vm.OutputPath = "";
        Assert.Equal("保存先を選んでください。", vm.CreateBlockedReason);
        Assert.False(vm.CreateCommand.CanExecute(null));
    }

    [Fact]
    public void PickFiles_AddsThePickedFiles_AndNothingWhenCancelled()
    {
        vm.PickFilesCommand.Execute(null); // cancelled: the fake returns null
        Assert.Empty(vm.Items);

        ui.FilesResult = [MakeFile("a.txt"), MakeFile("b.txt")];
        vm.PickFilesCommand.Execute(null);
        Assert.Equal(["a.txt", "b.txt"], vm.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Create_Failure_ReachesFailed_WithLogPointer()
    {
        var f = MakeFile("report.txt");
        vm.AddPaths([f]);
        File.Delete(f);

        await vm.CreateCommand.ExecuteAsync(null);

        Assert.Equal(CreateStage.Failed, vm.Stage);
        Assert.Contains("ログ", vm.ErrorMessage);
        Assert.Contains(log.Directory, vm.ErrorMessage);
        Assert.DoesNotContain("at ", vm.ErrorMessage);
        Assert.Single(log.Errors);

        vm.BackToInputCommand.Execute(null);
        Assert.Equal(CreateStage.Input, vm.Stage);
    }

    [Fact]
    public async Task Create_UnexpectedException_ShowsGenericMessage()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        // A NUL in the path makes the job throw ArgumentException, not UserFacingException.
        vm.OutputPath = dir.File("report.zip") + "\u0000bad";
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal(CreateStage.Failed, vm.Stage);
        Assert.DoesNotContain("at ", vm.ErrorMessage);
        Assert.Contains("ログ", vm.ErrorMessage);
        Assert.Single(log.Errors);
    }

    [Fact]
    public async Task Create_Cancel_ReturnsToInput()
    {
        var big = dir.File("big.bin");
        using (var fs = File.Create(big))
        {
            var chunk = new byte[1 << 20];
            for (var i = 0; i < 200; i++) { RandomNumberGenerator.Fill(chunk); fs.Write(chunk); }
        }
        vm.AddPaths([big]);

        // Cancel when the first real progress arrives, so the work is certainly still running.
        var cancelled = false;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CreateViewModel.ProgressPercent) && vm.Stage == CreateStage.Working && !cancelled)
            {
                cancelled = true;
                vm.CancelCommand.Execute(null);
            }
        };
        await vm.CreateCommand.ExecuteAsync(null);

        Assert.True(cancelled);
        Assert.Equal(CreateStage.Input, vm.Stage);
        Assert.Equal("", vm.ErrorMessage);
        Assert.Equal([big], Directory.GetFileSystemEntries(dir.Path));
    }

    [Fact]
    public void CopyPassword_UsesSecretCopy()
    {
        vm.Password = "Abcd-1234-efgh";
        vm.CopyPasswordCommand.Execute(null);
        Assert.Equal(["Abcd-1234-efgh"], ui.Secrets);
        Assert.Empty(ui.Texts);
    }

    [Fact]
    public void CopyGuide_HasNoPassword()
    {
        vm.Password = "Abcd-1234-efgh";
        vm.CopyGuideCommand.Execute(null);
        var text = Assert.Single(ui.Texts);
        Assert.DoesNotContain("Abcd-1234-efgh", text);
        Assert.Equal(AdviceText.RecipientGuide(ArchivePreset.ZipAes256, true, false), text);
        Assert.Empty(ui.Secrets);
    }

    [Fact]
    public async Task Log_NeverContainsPassword()
    {
        const string pw = "Zq7k-Mn4p-Rt9w";
        var ok = MakeFile("ok.txt");
        vm.AddPaths([ok]);
        vm.Password = pw;
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal(CreateStage.Done, vm.Stage);

        var vm2 = new CreateViewModel(new CreateJob(TestSupport.Runner()), ui, log);
        var gone = MakeFile("gone.txt");
        vm2.AddPaths([gone]);
        vm2.Password = pw;
        File.Delete(gone);
        await vm2.CreateCommand.ExecuteAsync(null);
        Assert.Equal(CreateStage.Failed, vm2.Stage);

        Assert.NotEmpty(log.Infos);
        Assert.NotEmpty(log.Errors);
        Assert.DoesNotContain(log.All, m => m.Contains(pw) || m.Contains(pw.Length.ToString() + " 文字"));
    }

    [Fact]
    public async Task LeftInput_HandlerThrows_CreateStillCompletes()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.LeftInput += () => throw new InvalidOperationException("boom");

        await vm.CreateCommand.ExecuteAsync(null);

        Assert.Equal(CreateStage.Done, vm.Stage);
        Assert.Single(log.Errors);
    }

    [Fact]
    public async Task AddPaths_AfterLeavingInput_RaisesPathsRejected()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal(CreateStage.Done, vm.Stage);
        var other = MakeFile("late.txt");
        var got = new List<IReadOnlyList<string>>();
        vm.PathsRejected += got.Add;

        vm.AddPaths([other, dir.File("gone.txt")]);

        Assert.Equal([other], Assert.Single(got));
        Assert.Single(vm.Items);
    }

    [Fact]
    public async Task AddPaths_AfterLeavingInput_WithoutReceiver_LogsPaths()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        await vm.CreateCommand.ExecuteAsync(null);
        var other = MakeFile("late.txt");

        vm.AddPaths([other]);

        Assert.Contains(log.Infos, m => m.Contains(other));
    }

    [Fact]
    public async Task AddPaths_AfterLeavingInput_ReceiverThrows_IsLogged()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        await vm.CreateCommand.ExecuteAsync(null);
        vm.PathsRejected += _ => throw new InvalidOperationException("boom");

        vm.AddPaths([MakeFile("late.txt")]);

        Assert.Single(log.Errors);
    }

    [Fact]
    public async Task CopyPassword_AfterDone_UsesPasswordOfCreatedArchive()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.Password = "Abcd-1234-efgh";
        await vm.CreateCommand.ExecuteAsync(null);

        vm.Password = "Other-5678-xyz";
        vm.Preset = ArchivePreset.SevenZip;
        vm.CopyPasswordCommand.Execute(null);
        vm.CopyGuideCommand.Execute(null);

        Assert.Equal(["Abcd-1234-efgh"], ui.Secrets);
        Assert.Equal(AdviceText.RecipientGuide(ArchivePreset.ZipAes256, true, false), Assert.Single(ui.Texts));
    }

    [Fact]
    public void RemoveItem_OnlyWhileInput()
    {
        vm.AddPaths([MakeFile("a.txt"), MakeFile("b.txt")]);
        vm.RemoveItemCommand.Execute(vm.Items[0]);
        Assert.Single(vm.Items);
    }

    [Fact]
    public async Task RemoveItem_AfterDone_DoesNothing()
    {
        vm.AddPaths([MakeFile("a.txt")]);
        await vm.CreateCommand.ExecuteAsync(null);
        vm.RemoveItemCommand.Execute(vm.Items[0]);
        Assert.Single(vm.Items);
    }

    [Fact]
    public async Task Create_LateProgressDoesNotOverwriteDone()
    {
        var reporting = new ReportingRunner(TestSupport.Runner());
        var vm = new CreateViewModel(new CreateJob(reporting), ui, log);
        vm.AddPaths([MakeFile("report.txt")]);
        ui.Defer = true; // progress posts wait in a queue, as if the UI thread were busy
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal(CreateStage.Done, vm.Stage);
        Assert.True(reporting.Reports >= 1);
        Assert.NotEmpty(ui.Queued); // the reports really were queued, so the test can see the overwrite

        ui.Flush();

        Assert.Equal(100, vm.ProgressPercent);
    }

    [Fact]
    public async Task Create_GenericFailure_MessageIsExact()
    {
        vm.AddPaths([MakeFile("report.txt")]);
        vm.OutputPath = dir.File("report.zip") + "\u0000bad";
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal(@"書庫の作成に失敗しました。詳細はログ (C:\fake\logs) を確認してください。", vm.ErrorMessage);
    }

    [Fact]
    public async Task Create_UserFacingFailure_MessageIsExact()
    {
        var f = MakeFile("report.txt");
        vm.AddPaths([f]);
        File.Delete(f);
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal(@"ファイルが見つかりません: report.txt 詳細はログ (C:\fake\logs) を確認してください。", vm.ErrorMessage);
    }

    [Fact]
    public void PickArchive_RaisesExtractRequested()
    {
        var got = new List<string>();
        vm.ExtractRequested += got.Add;

        ui.ArchiveResult = @"C:\x\x.zip";
        vm.PickArchiveCommand.Execute(null);
        ui.ArchiveResult = null;
        vm.PickArchiveCommand.Execute(null);

        Assert.Equal([@"C:\x\x.zip"], got);
    }
}
