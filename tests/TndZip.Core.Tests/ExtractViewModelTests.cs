using TndZip.Core.Create;
using TndZip.Core.Extract;
using TndZip.Core.Ui;

namespace TndZip.Core.Tests;

public sealed class ExtractViewModelTests : IDisposable
{
    const string Pw = "Abcd-1234-efgh";
    readonly TempDir dir = new();
    readonly FakeUi ui = new();
    readonly FakeLog log = new();

    public void Dispose() => dir.Dispose();

    string Dest => Path.Combine(dir.Path, "dest");

    async Task<string> MakeArchive(string password)
    {
        var src = dir.File("note.txt");
        File.WriteAllText(src, "sample body");
        var path = dir.File(password.Length > 0 ? "secret.zip" : "plain.zip");
        await new CreateJob(TestSupport.Runner()).RunAsync(
            new CreateOptions([src], path, ArchivePreset.ZipAes256, password, false), null, default);
        Directory.CreateDirectory(Dest);
        return path;
    }

    ExtractViewModel Vm(string archive) =>
        new(new ExtractJob(TestSupport.Runner()), ui, log, archive, Dest);

    [Fact]
    public async Task Extract_HiddenNamesZip_SaysTheInnerZipWasUnpacked()
    {
        var src = dir.File("note.txt");
        File.WriteAllText(src, "sample body");
        var path = dir.File("hidden.zip");
        await new CreateJob(TestSupport.Runner()).RunAsync(
            new CreateOptions([src], path, ArchivePreset.ZipAes256, "Kf7mQ2xT-9wLp", true), null, default);
        Directory.CreateDirectory(Dest);
        var vm = Vm(path);
        await vm.StartAsync();
        vm.Password = "Kf7mQ2xT-9wLp";
        await vm.SubmitPasswordCommand.ExecuteAsync(null);

        Assert.Equal(ExtractStage.Done, vm.Stage);
        Assert.Equal("1 個のファイルを保存しました。\n中の ZIP も続けて展開しました。", vm.ResultMessage);
        Assert.Equal("sample body", File.ReadAllText(Path.Combine(vm.FolderPath, "note.txt")));
        Assert.Contains(log.Infos, m => m.Contains("中の ZIP も展開"));
    }

    [Fact]
    public async Task Extract_NoPassword_ReachesDone()
    {
        var vm = Vm(await MakeArchive(""));
        await vm.StartAsync();
        Assert.Equal(ExtractStage.Done, vm.Stage);
        Assert.Equal("1 個のファイルを保存しました。", vm.ResultMessage);
        Assert.Equal("plain", vm.FolderName);
        Assert.Equal(Path.Combine(Dest, "plain"), vm.FolderPath);
        Assert.True(File.Exists(Path.Combine(Dest, "plain", "note.txt")) || File.Exists(Path.Combine(Dest, "note.txt")));
        vm.OpenFolderCommand.Execute(null);
        Assert.Single(ui.OpenedFolders);
    }

    [Fact]
    public async Task Extract_Encrypted_AsksThenSucceeds()
    {
        var vm = Vm(await MakeArchive(Pw));
        await vm.StartAsync();
        Assert.Equal(ExtractStage.NeedPassword, vm.Stage);

        vm.Password = Pw;
        await vm.SubmitPasswordCommand.ExecuteAsync(null);

        Assert.Equal(ExtractStage.Done, vm.Stage);
        Assert.Null(vm.PasswordError);
    }

    [Fact]
    public async Task Extract_WrongPassword_AsksAgain()
    {
        var vm = Vm(await MakeArchive(Pw));
        await vm.StartAsync();

        vm.Password = "wrong-pass-1";
        await vm.SubmitPasswordCommand.ExecuteAsync(null);
        Assert.Equal(ExtractStage.NeedPassword, vm.Stage);
        Assert.Equal("パスワードが違います。", vm.PasswordError);

        vm.Password = Pw;
        await vm.SubmitPasswordCommand.ExecuteAsync(null);
        Assert.Equal(ExtractStage.Done, vm.Stage);
        Assert.Null(vm.PasswordError);
    }

    [Fact]
    public async Task Extract_PasswordWithNewline_IsRejected()
    {
        var vm = Vm(await MakeArchive(Pw));
        await vm.StartAsync();
        vm.Password = Pw + "\n";
        await vm.SubmitPasswordCommand.ExecuteAsync(null);
        Assert.Equal(ExtractStage.NeedPassword, vm.Stage);
        Assert.NotNull(vm.PasswordError);
    }

    [Fact]
    public async Task Extract_NotAnArchive_ReachesFailed()
    {
        var junk = dir.File("junk.zip");
        File.WriteAllText(junk, "this is not an archive");
        Directory.CreateDirectory(Dest);
        var vm = Vm(junk);

        await vm.StartAsync();

        Assert.Equal(ExtractStage.Failed, vm.Stage);
        Assert.Contains("展開できないか、ファイルが壊れています", vm.ErrorMessage);
        Assert.Contains("ログ", vm.ErrorMessage);
        Assert.Single(log.Errors);
    }

    [Fact]
    public async Task SubmitPassword_WhenDone_DoesNothing()
    {
        var vm = Vm(await MakeArchive(Pw));
        await vm.StartAsync();
        vm.Password = Pw;
        await vm.SubmitPasswordCommand.ExecuteAsync(null);
        Assert.Equal(ExtractStage.Done, vm.Stage);

        Assert.False(vm.SubmitPasswordCommand.CanExecute(null));
        vm.SubmitPasswordCommand.Execute(null);
        await vm.SubmitPasswordCommand.ExecuteAsync(null);

        Assert.Single(Directory.GetFileSystemEntries(Dest));
        Assert.Equal(ExtractStage.Done, vm.Stage);
    }

    [Fact]
    public async Task SubmitPassword_CanExecuteOnlyWhileNeedPassword()
    {
        var vm = Vm(await MakeArchive(Pw));
        Assert.False(vm.SubmitPasswordCommand.CanExecute(null)); // Probing
        await vm.StartAsync();
        Assert.True(vm.SubmitPasswordCommand.CanExecute(null));
    }

    [Fact]
    public async Task StartAsync_Twice_ExtractsOnce()
    {
        var vm = Vm(await MakeArchive(""));
        await vm.StartAsync();
        await vm.StartAsync();
        Assert.Single(Directory.GetFileSystemEntries(Dest));
    }

    [Fact]
    public async Task Extract_LateProgressDoesNotOverwriteDone()
    {
        var archive = await MakeArchive("");
        var reporting = new ReportingRunner(TestSupport.Runner());
        var vm = new ExtractViewModel(new ExtractJob(reporting), ui, log, archive, Dest);
        ui.Defer = true;
        await vm.StartAsync();
        Assert.Equal(ExtractStage.Done, vm.Stage);
        Assert.True(reporting.Reports >= 1);
        Assert.NotEmpty(ui.Queued); // the late reports really were queued
        ui.Flush();
        Assert.Equal(100, vm.ProgressPercent);
    }

    [Fact]
    public async Task Extract_NotAnArchive_MessageIsExact()
    {
        var junk = dir.File("junk.zip");
        File.WriteAllText(junk, "this is not an archive");
        Directory.CreateDirectory(Dest);
        var vm = Vm(junk);
        await vm.StartAsync();
        Assert.Equal(@"この形式は展開できないか、ファイルが壊れています。 詳細はログ (C:\fake\logs) を確認してください。", vm.ErrorMessage);
    }

    [Fact]
    public async Task Extract_Log_NeverContainsPassword()
    {
        var vm = Vm(await MakeArchive(Pw));
        await vm.StartAsync();
        vm.Password = "wrong-pass-1";
        await vm.SubmitPasswordCommand.ExecuteAsync(null);
        vm.Password = Pw;
        await vm.SubmitPasswordCommand.ExecuteAsync(null);
        Assert.NotEmpty(log.Infos);
        Assert.DoesNotContain(log.All, m => m.Contains(Pw) || m.Contains("wrong-pass-1"));
    }
}
