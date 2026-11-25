using System.IO.Compression;
using TndZip.Core.Create;
using TndZip.Core.Extract;

namespace TndZip.Core.Tests;

public class ExtractJobTests
{
    static ExtractJob Job() => new(TestSupport.Runner());

    static async Task<string> MakeArchive(TempDir dir, ArchivePreset preset, string pw, string name = "送付")
    {
        var (inputs, outDir) = JobFixture.Make(dir);
        var r = await new CreateJob(TestSupport.Runner()).RunAsync(
            JobFixture.Opts(inputs, Path.Combine(outDir, name + PresetArgs.Extension(preset)), preset, pw), null, default);
        return r.ArchivePath;
    }

    [Fact]
    public async Task Probe_Cases()
    {
        using var dir = new TempDir();
        var plain = await MakeArchive(dir, ArchivePreset.ZipAes256, "", "plain");
        var aes = await MakeArchive(dir, ArchivePreset.ZipAes256, JobFixture.Pw, "aes");
        var seven = await MakeArchive(dir, ArchivePreset.SevenZip, JobFixture.Pw, "seven");
        var text = dir.File("note.zip");
        File.WriteAllText(text, "ただのテキスト");

        Assert.Equal(PasswordNeed.NotNeeded, await Job().ProbeAsync(plain, default));
        Assert.Equal(PasswordNeed.Needed, await Job().ProbeAsync(aes, default));
        Assert.Equal(PasswordNeed.Needed, await Job().ProbeAsync(seven, default));
        await Assert.ThrowsAsync<UserFacingException>(() => Job().ProbeAsync(text, default));
    }

    [Fact]
    public async Task Extract_RightPassword_RestoresFiles()
    {
        using var dir = new TempDir();
        var zip = await MakeArchive(dir, ArchivePreset.ZipAes256, JobFixture.Pw);
        var dest = dir.File("dest");
        Directory.CreateDirectory(dest);

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Equal(Path.Combine(dest, "送付"), r.FolderPath);
        Assert.Equal("架空の内容 A", File.ReadAllText(Path.Combine(r.FolderPath, "a.txt")));
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, File.ReadAllBytes(Path.Combine(r.FolderPath, "b.bin")));
        Assert.Equal("架空の内容 C", File.ReadAllText(Path.Combine(r.FolderPath, "送付資料", "c.txt")));
    }

    // 2026-11-25, office PC: another program had a just-extracted file open, Windows refused to rename the folder
    // above it ("Access to the path ... is denied"), and the extraction was thrown away.
    [Fact]
    public async Task Extract_FileHeldBriefly_WaitsAndSucceeds()
    {
        using var dir = new TempDir();
        var zip = await MakeArchive(dir, ArchivePreset.ZipAes256, JobFixture.Pw);
        var dest = dir.File("dest");
        Directory.CreateDirectory(dest);
        using var runner = new HoldingRunner(TestSupport.Runner(), HoldingRunner.FirstExtractedFile,
            FileShare.ReadWrite | FileShare.Delete, TimeSpan.FromSeconds(1));

        var r = await new ExtractJob(runner).RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.True(runner.HeldOnce);
        Assert.Equal("架空の内容 A", File.ReadAllText(Path.Combine(r.FolderPath, "a.txt")));
        Assert.Single(Directory.GetFileSystemEntries(dest));
    }

    [Fact]
    public async Task Extract_FileHeldTooLong_KeepsWhatWasExtracted()
    {
        using var dir = new TempDir();
        var zip = await MakeArchive(dir, ArchivePreset.ZipAes256, JobFixture.Pw);
        var dest = dir.File("dest");
        Directory.CreateDirectory(dest);
        using var runner = new HoldingRunner(TestSupport.Runner(), HoldingRunner.FirstExtractedFile,
            FileShare.ReadWrite | FileShare.Delete, Timeout.InfiniteTimeSpan);
        var job = new ExtractJob(runner) { MoveWait = TimeSpan.FromMilliseconds(600) };

        var ex = await Assert.ThrowsAsync<UserFacingException>(() => job.RunAsync(zip, dest, JobFixture.Pw, null, default));

        var kept = Assert.Single(Directory.GetFileSystemEntries(dest));
        Assert.Contains("移せませんでした", ex.Message);
        Assert.Contains(kept, ex.Message);
        Assert.Equal("架空の内容 A", File.ReadAllText(Path.Combine(kept, "a.txt")));
    }

    [Fact]
    public async Task Extract_ArchiveNamedDotZip_StaysInsideDestination()
    {
        using var dir = new TempDir();
        var zip = await MakeArchive(dir, ArchivePreset.ZipAes256, JobFixture.Pw, "");
        Assert.Equal(".zip", Path.GetFileName(zip));
        var dest = dir.File("dest");
        Directory.CreateDirectory(dest);
        var before = Directory.GetFileSystemEntries(dir.Path).Order().ToList();

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Equal(dest, Path.GetDirectoryName(r.FolderPath));
        Assert.Equal(before, Directory.GetFileSystemEntries(dir.Path).Order().ToList());
        Assert.Single(Directory.GetFileSystemEntries(dest));
    }

    [Fact]
    public async Task Extract_WrongPassword_LeavesNothing()
    {
        using var dir = new TempDir();
        var zip = await MakeArchive(dir, ArchivePreset.ZipAes256, JobFixture.Pw);
        var dest = dir.File("dest");
        Directory.CreateDirectory(dest);

        await Assert.ThrowsAsync<WrongPasswordException>(() => Job().RunAsync(zip, dest, "Zzz-0000-other", null, default));
        Assert.Empty(Directory.GetFileSystemEntries(dest));
    }

    static async Task<string> MakeReadOnlyArchive(TempDir dir)
    {
        var src = dir.File("src");
        Directory.CreateDirectory(src);
        var f = Path.Combine(src, "ro.txt");
        File.WriteAllText(f, "架空の読み取り専用");
        File.SetAttributes(f, FileAttributes.ReadOnly);
        Directory.CreateDirectory(dir.File("out"));
        var r = await new CreateJob(TestSupport.Runner()).RunAsync(JobFixture.Opts(
            [f], dir.File("out\\送付.zip"), ArchivePreset.ZipAes256), null, default);
        return r.ArchivePath;
    }

    [Fact]
    public async Task Extract_WrongPassword_WithReadOnlyFile_LeavesNothing()
    {
        using var dir = new TempDir();
        var dest = dir.File("dest");
        Directory.CreateDirectory(dest);
        try
        {
            var zip = await MakeReadOnlyArchive(dir);
            await Assert.ThrowsAsync<WrongPasswordException>(() => Job().RunAsync(zip, dest, "Zzz-0000-other", null, default));
            Assert.Empty(Directory.GetFileSystemEntries(dest));
        }
        finally { JobFixture.ClearReadOnly(dir.Path); }
    }

    [Fact]
    public async Task Extract_ReadOnlyFile_RightPassword_Restores()
    {
        using var dir = new TempDir();
        var dest = dir.File("dest");
        Directory.CreateDirectory(dest);
        try
        {
            var zip = await MakeReadOnlyArchive(dir);
            var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);
            Assert.Equal("架空の読み取り専用", File.ReadAllText(Path.Combine(r.FolderPath, "ro.txt")));
            Assert.Equal([r.FolderPath], Directory.GetFileSystemEntries(dest));
        }
        finally { JobFixture.ClearReadOnly(dir.Path); }
    }

    [Fact]
    public async Task Extract_ExistingFolder_GetsNumber()
    {
        using var dir = new TempDir();
        var zip = await MakeArchive(dir, ArchivePreset.ZipAes256, JobFixture.Pw);
        var dest = dir.File("dest");
        Directory.CreateDirectory(Path.Combine(dest, "送付"));
        File.WriteAllText(Path.Combine(dest, "送付", "old.txt"), "old");

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Equal(Path.Combine(dest, "送付 (2)"), r.FolderPath);
        Assert.Equal(["old.txt"], Directory.GetFileSystemEntries(Path.Combine(dest, "送付")).Select(Path.GetFileName));
        Assert.Equal("old", File.ReadAllText(Path.Combine(dest, "送付", "old.txt")));
    }

    [Fact]
    public async Task Extract_SingleRootFolder_IsNotNested()
    {
        using var dir = new TempDir();
        var src = dir.File("src");
        Directory.CreateDirectory(Path.Combine(src, "図面"));
        File.WriteAllText(Path.Combine(src, "図面", "d.txt"), "架空の図面");
        Directory.CreateDirectory(dir.File("out"));
        var r0 = await new CreateJob(TestSupport.Runner()).RunAsync(JobFixture.Opts(
            [Path.Combine(src, "図面")], dir.File("out\\送付.zip"), ArchivePreset.ZipAes256), null, default);
        var dest = dir.File("dest");
        Directory.CreateDirectory(dest);

        var r = await Job().RunAsync(r0.ArchivePath, dest, JobFixture.Pw, null, default);

        Assert.Equal(Path.Combine(dest, "図面"), r.FolderPath);
        Assert.Equal("架空の図面", File.ReadAllText(Path.Combine(dest, "図面", "d.txt")));
        Assert.False(Directory.Exists(Path.Combine(dest, "送付")));
        Assert.Equal(["図面"], Directory.GetFileSystemEntries(dest).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Extract_TraversalEntry_StaysInside()
    {
        using var dir = new TempDir();
        var zip = dir.File("evil.zip");
        using (var za = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            foreach (var n in new[] { @"..\..\outside.txt", "inside.txt" })
            {
                using var w = new StreamWriter(za.CreateEntry(n).Open());
                w.Write("架空");
            }
        }
        var dest = dir.File(@"a\b\c");
        Directory.CreateDirectory(dest);

        await Job().RunAsync(zip, dest, "", null, default);

        var outside = Directory.EnumerateFiles(dir.Path, "outside.txt", SearchOption.AllDirectories)
            .Where(p => !p.StartsWith(dest + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(outside);
        Assert.NotEmpty(Directory.EnumerateFiles(dest, "inside.txt", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Extract_PropagatesZoneIdentifier()
    {
        using var dir = new TempDir();
        var zip = await MakeArchive(dir, ArchivePreset.ZipAes256, JobFixture.Pw);
        File.WriteAllText(zip + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        var dest = dir.File("dest");
        Directory.CreateDirectory(dest);

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Contains("ZoneId=3", File.ReadAllText(Path.Combine(r.FolderPath, "a.txt") + ":Zone.Identifier"));
    }

    [Fact]
    public async Task Extract_NotAnArchive_LeavesNothing()
    {
        using var dir = new TempDir();
        var text = dir.File("note.zip");
        File.WriteAllText(text, "ただのテキスト");
        var dest = dir.File("dest");
        Directory.CreateDirectory(dest);

        await Assert.ThrowsAsync<UserFacingException>(() => Job().RunAsync(text, dest, "", null, default));
        Assert.Empty(Directory.GetFileSystemEntries(dest));
    }
}
