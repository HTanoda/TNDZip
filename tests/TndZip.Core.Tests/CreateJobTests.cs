using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using TndZip.Core.Create;
using TndZip.Core.SevenZip;

namespace TndZip.Core.Tests;

internal static class JobFixture
{
    public const string Pw = "Kf7mQ2xT-9wLp";

    // <dir>\src has a.txt, b.bin and the folder 送付資料 (holding c.txt); <dir>\out is the destination.
    public static (string[] Inputs, string Out) Make(TempDir dir)
    {
        var src = dir.File("src");
        Directory.CreateDirectory(Path.Combine(src, "送付資料"));
        File.WriteAllText(Path.Combine(src, "a.txt"), "架空の内容 A");
        File.WriteAllBytes(Path.Combine(src, "b.bin"), [1, 2, 3, 4, 5, 6, 7, 8]);
        File.WriteAllText(Path.Combine(src, "送付資料", "c.txt"), "架空の内容 C");
        Directory.CreateDirectory(dir.File("out"));
        return ([Path.Combine(src, "a.txt"), Path.Combine(src, "b.bin"), Path.Combine(src, "送付資料")], dir.File("out"));
    }

    public static CreateOptions Opts(string[] inputs, string outPath, ArchivePreset preset, string pw = Pw, bool hide = false)
        => new(inputs, outPath, preset, pw, hide);

    public static async Task<ArchiveListing> ListAsync(string archive, string pw)
    {
        IReadOnlyList<string> args; string? stdin = null;
        if (pw.Length == 0) args = ["l", "-slt", archive];
        else if (archive.EndsWith(".7z")) { args = ["l", "-slt", archive]; stdin = pw; }
        else args = ["l", "-slt", "-p", archive];
        var r = await TestSupport.Runner().RunAsync(args, stdin, null, default);
        Assert.Equal(0, r.ExitCode);
        return ArchiveListing.Parse(r.StdOut);
    }

    // Tests that set the read-only attribute call this before TempDir.Dispose, which cannot delete read-only items.
    public static void ClearReadOnly(string root)
    {
        foreach (var p in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
            File.SetAttributes(p, File.GetAttributes(p) & ~FileAttributes.ReadOnly);
    }

    public static async Task<int> TestExitAsync(string archive, string? pw)
        => (await TestSupport.Runner().RunAsync(["t", archive, "-bso0"], pw, null, default)).ExitCode;

    public static async Task ExtractAsync(string archive, string outDir, string? pw)
    {
        var r = await TestSupport.Runner().RunAsync(["x", archive, "-o" + outDir, "-bso0"], pw, null, default);
        Assert.Equal(0, r.ExitCode);
    }
}

// Passes everything to the real runner, except that "t" reports exit code 2.
internal sealed class FailingTestRunner(ISevenZipRunner inner) : ISevenZipRunner
{
    public Task<SevenZipResult> RunAsync(IReadOnlyList<string> args, string? stdinLine,
        IProgress<int>? progress, CancellationToken ct)
        => args[0] == "t"
            ? Task.FromResult(new SevenZipResult(2, "", "ERROR: fake"))
            : inner.RunAsync(args, stdinLine, progress, ct);
}

public class CreateJobTests
{
    static CreateJob Job() => new(TestSupport.Runner());

    static string[] Leftovers(string dir) => Directory.GetFileSystemEntries(dir);

    [Theory]
    [InlineData(ArchivePreset.ZipAes256, ".zip")]
    [InlineData(ArchivePreset.ZipCompatible, ".zip")]
    [InlineData(ArchivePreset.SevenZip, ".7z")]
    public async Task Create_EachPreset_UsesExpectedMethod(ArchivePreset preset, string ext)
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var result = await Job().RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付" + ext), preset), null, default);

        Assert.True(File.Exists(result.ArchivePath));
        Assert.Equal(3, result.FileCount);
        var listing = await JobFixture.ListAsync(result.ArchivePath, JobFixture.Pw);
        var files = listing.Entries.Where(e => !e.IsFolder).ToList();
        Assert.Equal(3, files.Count);
        var marker = PresetArgs.ExpectedMethodMarker(preset);
        Assert.All(files, e => Assert.True(e.Encrypted, e.Path));
        if (preset == ArchivePreset.SevenZip) Assert.Contains(listing.AllMethods, m => m.Contains(marker));
        else Assert.All(files, e => Assert.Contains(marker, e.Method));
    }

    // Same cause as Extract_FileHeldBriefly_WaitsAndSucceeds: a program that reads the new archive without sharing
    // "delete" blocks the rename to the final name until it lets go.
    [Fact]
    public async Task Create_ArchiveHeldBriefly_WaitsAndSucceeds()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        using var runner = new HoldingRunner(TestSupport.Runner(), HoldingRunner.BuiltArchive,
            FileShare.Read, TimeSpan.FromSeconds(1));

        var r = await new CreateJob(runner).RunAsync(
            JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256), null, default);

        Assert.True(runner.HeldOnce);
        Assert.Equal(0, await JobFixture.TestExitAsync(r.ArchivePath, JobFixture.Pw));
        Assert.Empty(Directory.GetDirectories(outDir, ".tndzip-*"));
    }

    [Fact]
    public async Task Create_OpensWithPassword_NotWithAnother()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var r = await Job().RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256), null, default);
        Assert.Equal(0, await JobFixture.TestExitAsync(r.ArchivePath, JobFixture.Pw));
        Assert.Equal(2, await JobFixture.TestExitAsync(r.ArchivePath, "Zzz-0000-other"));
    }

    [Fact]
    public async Task Create_NeverPutsPasswordInArgs()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var rec = new RecordingRunner(TestSupport.Runner());
        await new CreateJob(rec).RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256), null, default);

        Assert.NotEmpty(rec.Calls);
        Assert.All(rec.Calls, c => Assert.DoesNotContain(c.Args, a => a.Contains(JobFixture.Pw)));
        Assert.All(rec.Calls.Where(c => c.Args[0] is "a" or "t"), c => Assert.Equal(JobFixture.Pw, c.StdinLine));
        Assert.Contains(rec.Calls, c => c.Args[0] == "a");
        Assert.Contains(rec.Calls, c => c.Args[0] == "t");
    }

    [Fact]
    public async Task Create_NoPassword_IsPlain()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var rec = new RecordingRunner(TestSupport.Runner());
        var r = await new CreateJob(rec).RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256, ""), null, default);

        var listing = await JobFixture.ListAsync(r.ArchivePath, "");
        Assert.NotEmpty(listing.Entries);
        Assert.All(listing.Entries, e => Assert.False(e.Encrypted, e.Path));
        Assert.All(rec.Calls, c => Assert.DoesNotContain(c.Args, a => a.StartsWith("-p")));
    }

    [Fact]
    public async Task Create_HideNames_ShowsOnlyInnerZip()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var r = await Job().RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256, hide: true), null, default);

        var outer = await JobFixture.ListAsync(r.ArchivePath, JobFixture.Pw);
        var item = Assert.Single(outer.Entries, e => !e.IsFolder);
        Assert.Equal("送付.zip", item.Path);
        Assert.True(item.Encrypted);
        Assert.Equal(3, r.FileCount);

        var x = dir.File("x");
        await JobFixture.ExtractAsync(r.ArchivePath, x, JobFixture.Pw);
        var inner = await JobFixture.ListAsync(Path.Combine(x, "送付.zip"), "");
        var names = inner.Entries.Select(e => e.Path.Replace('/', '\\')).ToList();
        Assert.Contains("a.txt", names);
        Assert.Contains("b.bin", names);
        Assert.Contains(@"送付資料\c.txt", names);
    }

    [Fact]
    public async Task Create_ExistingName_GetsNumber_AndLeavesOld()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var want = Path.Combine(outDir, "送付.zip");
        File.WriteAllText(want, "old");
        var r = await Job().RunAsync(JobFixture.Opts(inputs, want, ArchivePreset.ZipAes256), null, default);

        Assert.Equal(Path.Combine(outDir, "送付 (2).zip"), r.ArchivePath);
        Assert.Equal("old", File.ReadAllText(want));
    }

    [Fact]
    public async Task Create_LockedInput_Fails_AndLeavesNothing()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        using var held = new FileStream(inputs[1], FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var ex = await Assert.ThrowsAsync<UserFacingException>(() =>
            Job().RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256), null, default));
        Assert.Contains("読めないファイル", ex.Message);
        Assert.Empty(Leftovers(outDir));
    }

    [Fact]
    public async Task Create_Cancel_LeavesNothing()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var big = dir.File("big.bin");
        try
        {
            using (var fs = File.Create(big))
            {
                var buf = new byte[1 << 20];
                for (var i = 0; i < 200; i++) { RandomNumberGenerator.Fill(buf); fs.Write(buf); }
            }
            using var cts = new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                Job().RunAsync(JobFixture.Opts([big, .. inputs], Path.Combine(outDir, "送付.7z"), ArchivePreset.SevenZip),
                    new CancelOnProgress(cts), cts.Token));
            Assert.True(cts.IsCancellationRequested);
            Assert.Empty(Leftovers(outDir));
        }
        finally { File.Delete(big); }
    }

    [Fact]
    public async Task Create_DuplicateLeafNames_Refused()
    {
        using var dir = new TempDir();
        var (_, outDir) = JobFixture.Make(dir);
        Directory.CreateDirectory(dir.File("d1")); Directory.CreateDirectory(dir.File("d2"));
        File.WriteAllText(dir.File(@"d1\same.txt"), "1");
        File.WriteAllText(dir.File(@"d2\Same.txt"), "2");
        var rec = new RecordingRunner(TestSupport.Runner());

        var ex = await Assert.ThrowsAsync<UserFacingException>(() => new CreateJob(rec).RunAsync(
            JobFixture.Opts([dir.File(@"d1\same.txt"), dir.File(@"d2\Same.txt")], Path.Combine(outDir, "x.zip"), ArchivePreset.ZipAes256), null, default));
        Assert.Contains("ame.txt", ex.Message);
        Assert.Empty(rec.Calls);
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public async Task Create_ReadOnlyDestination_Refused()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var di = new DirectoryInfo(outDir);
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        var sec = di.GetAccessControl();
        sec.AddAccessRule(rule);
        di.SetAccessControl(sec);
        try
        {
            var ex = await Assert.ThrowsAsync<UserFacingException>(() =>
                Job().RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256), null, default));
            Assert.Equal("保存先に書き込めません。保存先を変更してください。", ex.Message);
        }
        finally
        {
            var undo = di.GetAccessControl();
            undo.RemoveAccessRule(rule);
            di.SetAccessControl(undo);
        }
    }

    [Fact]
    public async Task Create_OutputInsideInputFolder_Refused()
    {
        using var dir = new TempDir();
        var folder = dir.File("送付");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.txt"), "x");
        var rec = new RecordingRunner(TestSupport.Runner());

        var ex = await Assert.ThrowsAsync<UserFacingException>(() => new CreateJob(rec).RunAsync(
            JobFixture.Opts([folder], Path.Combine(folder, "送付.zip"), ArchivePreset.ZipAes256), null, default));
        Assert.Contains("入れるフォルダーの中", ex.Message);
        Assert.Empty(rec.Calls);
    }

    [Theory]
    [InlineData(ArchivePreset.ZipAes256)]
    [InlineData(ArchivePreset.ZipCompatible)]
    [InlineData(ArchivePreset.SevenZip)]
    public async Task Create_EmptyFileAndEmptyFolder_AreKept(ArchivePreset preset)
    {
        using var dir = new TempDir();
        Directory.CreateDirectory(dir.File("out"));
        var src = dir.File("src");
        Directory.CreateDirectory(Path.Combine(src, "空"));
        File.WriteAllBytes(Path.Combine(src, "e.txt"), []);
        File.WriteAllText(Path.Combine(src, "f.txt"), "架空");
        var ext = PresetArgs.Extension(preset);

        var r = await Job().RunAsync(JobFixture.Opts(
            [Path.Combine(src, "e.txt"), Path.Combine(src, "空"), Path.Combine(src, "f.txt")],
            dir.File("out\\送付" + ext), preset), null, default);

        Assert.Equal(2, r.FileCount);
        var x = dir.File("x");
        await JobFixture.ExtractAsync(r.ArchivePath, x, JobFixture.Pw);
        Assert.Equal(0, new FileInfo(Path.Combine(x, "e.txt")).Length);
        Assert.True(Directory.Exists(Path.Combine(x, "空")));
        Assert.Equal("架空", File.ReadAllText(Path.Combine(x, "f.txt")));
    }

    [Fact]
    public async Task Create_OddNames_RoundTrip()
    {
        using var dir = new TempDir();
        Directory.CreateDirectory(dir.File("out"));
        var src = dir.File("src");
        Directory.CreateDirectory(Path.Combine(src, "日本語フォルダー"));
        File.WriteAllText(Path.Combine(src, "見積 書 (2)&'#.txt"), "中身 1");
        File.WriteAllText(Path.Combine(src, "日本語フォルダー", "中.txt"), "中身 2");

        var r = await Job().RunAsync(JobFixture.Opts(
            [Path.Combine(src, "見積 書 (2)&'#.txt"), Path.Combine(src, "日本語フォルダー")],
            dir.File("out\\送付.zip"), ArchivePreset.ZipAes256), null, default);

        var x = dir.File("x");
        await JobFixture.ExtractAsync(r.ArchivePath, x, JobFixture.Pw);
        Assert.Equal("中身 1", File.ReadAllText(Path.Combine(x, "見積 書 (2)&'#.txt")));
        Assert.Equal("中身 2", File.ReadAllText(Path.Combine(x, "日本語フォルダー", "中.txt")));
    }

    [Theory]
    [InlineData(ArchivePreset.ZipAes256)]
    [InlineData(ArchivePreset.ZipCompatible)]
    [InlineData(ArchivePreset.SevenZip)]
    public async Task Create_ReadOnlyFolder_IsNotCountedAsFile(ArchivePreset preset)
    {
        using var dir = new TempDir();
        Directory.CreateDirectory(dir.File("out"));
        var folder = dir.File(@"src\読取専用");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "f.txt"), "架空");
        File.SetAttributes(folder, FileAttributes.Directory | FileAttributes.ReadOnly);
        try
        {
            var r = await Job().RunAsync(JobFixture.Opts([folder],
                dir.File("out\\送付" + PresetArgs.Extension(preset)), preset), null, default);
            Assert.Equal(1, r.FileCount);
        }
        finally { JobFixture.ClearReadOnly(dir.Path); File.SetAttributes(folder, FileAttributes.Directory); }
    }

    [Fact]
    public async Task Create_HideNames_Cancel_LeavesNothing()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var big = dir.File("big.bin");
        try
        {
            using (var fs = File.Create(big))
            {
                var buf = new byte[1 << 20];
                for (var i = 0; i < 200; i++) { RandomNumberGenerator.Fill(buf); fs.Write(buf); }
            }
            using var cts = new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                Job().RunAsync(JobFixture.Opts([big, .. inputs], Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256, hide: true),
                    new CancelOnProgress(cts), cts.Token));
            Assert.True(cts.IsCancellationRequested);
            Assert.Empty(Leftovers(outDir));
        }
        finally { File.Delete(big); }
    }

    [Fact]
    public async Task Create_HideNames_VerificationFailure_LeavesNothing()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var job = new CreateJob(new FailingTestRunner(TestSupport.Runner()));

        await Assert.ThrowsAsync<UserFacingException>(() =>
            job.RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256, hide: true), null, default));
        Assert.Empty(Leftovers(outDir));
    }

    [Fact]
    public async Task Create_HideNames_Success_LeavesOnlyTheArchive()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var r = await Job().RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256, hide: true), null, default);

        Assert.Equal([r.ArchivePath], Leftovers(outDir));
    }

    [Fact]
    public async Task Create_VerificationFailure_IsReported()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var job = new CreateJob(new FailingTestRunner(TestSupport.Runner()));

        var ex = await Assert.ThrowsAsync<UserFacingException>(() =>
            job.RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256), null, default));
        Assert.Equal("作った書庫を確かめられませんでした。もう一度作成してください。", ex.Message);
        Assert.Empty(Leftovers(outDir));
    }

    [Fact]
    public async Task Create_VerificationFailure_Carries7zOutput()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var job = new CreateJob(new FailingTestRunner(TestSupport.Runner()));

        var ex = await Assert.ThrowsAsync<UserFacingException>(() =>
            job.RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipAes256), null, default));
        Assert.True(ex.Data.Contains("7z"));
        Assert.Contains("ERROR: fake", (string)ex.Data["7z"]!);
    }

    [Fact]
    public async Task Create_HideNames_WithZipCompatible_IsIgnored()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var r = await Job().RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.zip"), ArchivePreset.ZipCompatible, hide: true), null, default);

        var outer = await JobFixture.ListAsync(r.ArchivePath, JobFixture.Pw);
        var names = outer.Entries.Where(e => !e.IsFolder).Select(e => e.Path.Replace('/', '\\')).ToList();
        Assert.Contains("a.txt", names);
        Assert.Contains(@"送付資料\c.txt", names);
        Assert.DoesNotContain("送付.zip", names);
        Assert.All(outer.Entries.Where(e => !e.IsFolder), e => Assert.Contains("ZipCrypto", e.Method));
    }

    [Fact]
    public async Task Create_SevenZip_HeadersAreEncrypted()
    {
        using var dir = new TempDir();
        var (inputs, outDir) = JobFixture.Make(dir);
        var r = await Job().RunAsync(JobFixture.Opts(inputs, Path.Combine(outDir, "送付.7z"), ArchivePreset.SevenZip), null, default);

        var l = await TestSupport.Runner().RunAsync(["l", "-slt", "-p", r.ArchivePath], null, null, default);
        Assert.NotEqual(0, l.ExitCode);
        Assert.Contains("Cannot open encrypted archive", l.StdErr);
    }
}
