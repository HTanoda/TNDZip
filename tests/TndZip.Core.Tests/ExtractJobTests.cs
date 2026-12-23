using System.IO.Compression;
using TndZip.Core.Create;
using TndZip.Core.Extract;
using TndZip.Core.Ui;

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

    // 2026-11-25 and 2026-12-23, office PC: another program had just-extracted files open for longer than 30 seconds, and
    // Windows refuses to rename a folder above an open file. The files must not need a move once they are extracted.
    [Fact]
    public async Task Extract_FileHeldForGood_Succeeds()
    {
        using var dir = new TempDir();
        var zip = await MakeArchive(dir, ArchivePreset.ZipAes256, JobFixture.Pw);
        var dest = Dest(dir);
        using var runner = new HoldingRunner(TestSupport.Runner(), HoldingRunner.FirstExtractedFile,
            FileShare.Read, Timeout.InfiniteTimeSpan);
        var job = new ExtractJob(runner) { MoveWait = TimeSpan.FromMilliseconds(600) };

        var r = await job.RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.True(runner.HeldOnce);
        Assert.Equal(Path.Combine(dest, "送付"), r.FolderPath);
        Assert.Equal(3, r.FileCount);
        Assert.Equal(["送付"], Directory.GetFileSystemEntries(dest).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Extract_SingleRootFolder_FileHeldForGood_Succeeds()
    {
        using var dir = new TempDir();
        var zip = await MakeSingleRootArchive(dir);
        var dest = Dest(dir);
        using var runner = new HoldingRunner(TestSupport.Runner(), HoldingRunner.FirstExtractedFile,
            FileShare.Read, Timeout.InfiniteTimeSpan);
        var job = new ExtractJob(runner) { MoveWait = TimeSpan.FromMilliseconds(600) };

        var r = await job.RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.True(runner.HeldOnce);
        Assert.Equal(Path.Combine(dest, "図面"), r.FolderPath);
        Assert.True(File.Exists(Path.Combine(r.FolderPath, "d.txt")));
    }

    // Without the number the two would mix. The root folder keeps its own name inside: lifting it would need a move.
    [Fact]
    public async Task Extract_SingleRootFolder_ExistingFolder_GoesIntoANumberedFolder()
    {
        using var dir = new TempDir();
        var zip = await MakeSingleRootArchive(dir);
        var dest = Dest(dir);
        Directory.CreateDirectory(Path.Combine(dest, "図面"));

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Equal(Path.Combine(dest, "図面 (2)"), r.FolderPath);
        Assert.Equal("架空の図面", File.ReadAllText(Path.Combine(r.FolderPath, "図面", "d.txt")));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(dest, "図面")));
    }

    // The folder name comes from the archive's own list, so a hostile one must not become a path.
    [Theory]
    [InlineData("../a.txt")]
    [InlineData("/a.txt")]
    [InlineData("C:/a.txt")]
    [InlineData("NUL/a.txt")]
    [InlineData("図面./a.txt")]
    public async Task Extract_UnsafeRootName_UsesTheArchiveName(string entry)
    {
        using var dir = new TempDir();
        var zip = dir.File("evil.zip");
        using (var za = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var w = new StreamWriter(za.CreateEntry(entry).Open()))
            w.Write("架空");
        var dest = Dest(dir);

        var r = await Job().RunAsync(zip, dest, "", null, default);

        Assert.Equal(Path.Combine(dest, "evil"), r.FolderPath);
        Assert.Equal(1, r.FileCount);
        Assert.Equal(["evil"], Directory.GetFileSystemEntries(dest).Select(Path.GetFileName));
        Assert.Equal(["dest", "evil.zip"], Directory.GetFileSystemEntries(dir.Path).Select(Path.GetFileName).Order());
    }

    // Windows drops a trailing space or dot from a folder name; 7-Zip must be sent to the folder that was really made.
    [Theory]
    [InlineData("送付 .zip", "送付")]
    [InlineData("...zip", "archive")]
    public async Task Extract_ArchiveNameEndsWithSpaceOrDot_StaysInsideDestination(string file, string folder)
    {
        using var dir = new TempDir();
        var zip = dir.File(file);
        File.Move(await MakeArchive(dir, ArchivePreset.ZipAes256, JobFixture.Pw), zip);
        var dest = Dest(dir);

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Equal(Path.Combine(dest, folder), r.FolderPath);
        Assert.Equal(3, r.FileCount);
        Assert.Equal([folder], Directory.GetFileSystemEntries(dest).Select(Path.GetFileName));
    }

    // Two archives with the same root folder, opened together: each must get a folder of its own.
    [Fact]
    public async Task Extract_SameNameAtTheSameTime_DoesNotMix()
    {
        using var dir = new TempDir();
        var zip = await MakeArchive(dir, ArchivePreset.ZipAes256, JobFixture.Pw);
        var dest = Dest(dir);

        var all = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => Task.Run(() => Job().RunAsync(zip, dest, JobFixture.Pw, null, default))));

        Assert.Equal(6, all.Select(r => r.FolderPath).Distinct().Count());
        Assert.All(all, r => Assert.Equal(3, r.FileCount));
        Assert.Equal(6, Directory.GetFileSystemEntries(dest).Length);
    }

    // A failed extraction that cannot be cleaned up leaves an incomplete folder under the real name: the user must be told.
    [Fact]
    public async Task Extract_Damaged_FileHeld_ReportsTheLeftFolder()
    {
        using var dir = new TempDir();
        var zip = dir.File("damaged.zip");
        using (var za = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (var n in new[] { "a.txt", "b.txt" })
                using (var w = new StreamWriter(za.CreateEntry(n, CompressionLevel.NoCompression).Open()))
                    w.Write("KAKUU-NAIYOU");
        var bytes = File.ReadAllBytes(zip);
        bytes[bytes.AsSpan().IndexOf("KAKUU"u8)] ^= 1;
        File.WriteAllBytes(zip, bytes);
        var dest = Dest(dir);
        using var runner = new HoldingRunner(TestSupport.Runner(), HoldingRunner.FirstExtractedFile,
            FileShare.Read, Timeout.InfiniteTimeSpan);
        var vm = new ExtractViewModel(new ExtractJob(runner), new FakeUi(), new FakeLog(), zip, dest);

        await vm.StartAsync();

        Assert.Equal(ExtractStage.Failed, vm.Stage);
        Assert.Contains(Path.Combine(dest, "damaged"), vm.ErrorMessage);
    }

    static async Task<string> MakeSingleRootArchive(TempDir dir)
    {
        var src = dir.File("src");
        Directory.CreateDirectory(Path.Combine(src, "図面"));
        File.WriteAllText(Path.Combine(src, "図面", "d.txt"), "架空の図面");
        return await Wrap(dir, [Path.Combine(src, "図面")], "送付");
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

    // "Hide file names" makes a ZIP that holds one ZIP. The user wants the files, not a second archive to extract by hand.

    static async Task<string> Wrap(TempDir dir, string[] inputs, string name, bool hide = false)
    {
        Directory.CreateDirectory(dir.File("out"));
        var r = await new CreateJob(TestSupport.Runner()).RunAsync(
            JobFixture.Opts(inputs, dir.File("out\\" + name + ".zip"), ArchivePreset.ZipAes256, JobFixture.Pw, hide), null, default);
        return r.ArchivePath;
    }

    static string Dest(TempDir dir)
    {
        var dest = dir.File("dest");
        Directory.CreateDirectory(dest);
        return dest;
    }

    [Fact]
    public async Task Extract_HiddenNamesZip_UnpacksTheInnerZip()
    {
        using var dir = new TempDir();
        var (inputs, _) = JobFixture.Make(dir);
        var zip = await Wrap(dir, inputs, "送付", hide: true);
        var dest = Dest(dir);

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Equal(Path.Combine(dest, "送付"), r.FolderPath);
        Assert.Equal("架空の内容 A", File.ReadAllText(Path.Combine(r.FolderPath, "a.txt")));
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, File.ReadAllBytes(Path.Combine(r.FolderPath, "b.bin")));
        Assert.Equal("架空の内容 C", File.ReadAllText(Path.Combine(r.FolderPath, "送付資料", "c.txt")));
        Assert.Equal(3, r.FileCount);
        Assert.True(r.UnpackedInner);
        Assert.Empty(Directory.GetFiles(r.FolderPath, "*.zip")); // the inner ZIP is not left beside its files
        Assert.Equal(["送付"], Directory.GetFileSystemEntries(dest).Select(Path.GetFileName)); // no work folder is left
    }

    [Fact]
    public async Task Extract_HiddenNamesZip_SingleRootFolder_IsNotNested()
    {
        using var dir = new TempDir();
        var src = dir.File("src");
        Directory.CreateDirectory(Path.Combine(src, "図面"));
        File.WriteAllText(Path.Combine(src, "図面", "d.txt"), "架空の図面");
        var zip = await Wrap(dir, [Path.Combine(src, "図面")], "送付", hide: true);
        var dest = Dest(dir);

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Equal(Path.Combine(dest, "図面"), r.FolderPath);
        Assert.Equal("架空の図面", File.ReadAllText(Path.Combine(dest, "図面", "d.txt")));
        Assert.Equal(["図面"], Directory.GetFileSystemEntries(dest).Select(Path.GetFileName));
    }

    // Only one level: a ZIP in a ZIP in a ZIP stops at the second one, so a crafted chain cannot keep the app extracting.
    [Fact]
    public async Task Extract_ZipInZipInZip_UnpacksOneLevelOnly()
    {
        using var dir = new TempDir();
        var (inputs, _) = JobFixture.Make(dir);
        var innermost = await MakeArchive(dir, ArchivePreset.ZipAes256, "", "innermost");
        var zip = await Wrap(dir, [innermost], "送付", hide: true); // 送付.zip holds 送付.zip, which holds innermost.zip
        var dest = Dest(dir);

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Equal(Path.Combine(dest, "送付"), r.FolderPath);
        Assert.Equal(["innermost.zip"], Directory.GetFileSystemEntries(r.FolderPath).Select(Path.GetFileName));
        Assert.Equal(File.ReadAllBytes(innermost), File.ReadAllBytes(Path.Combine(r.FolderPath, "innermost.zip")));
    }

    // The inner ZIP has a password of its own that the user did not give: hand over the inner ZIP as it is, as before.
    [Fact]
    public async Task Extract_InnerZipWithAnotherPassword_KeepsTheInnerZip()
    {
        using var dir = new TempDir();
        var inner = await MakeArchive(dir, ArchivePreset.ZipAes256, "Zx4-Another-Pw", "inner");
        var zip = await Wrap(dir, [inner], "送付");
        var dest = Dest(dir);

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Equal(Path.Combine(dest, "送付"), r.FolderPath);
        Assert.False(r.UnpackedInner);
        Assert.Equal(["inner.zip"], Directory.GetFileSystemEntries(r.FolderPath).Select(Path.GetFileName));
        Assert.Equal(File.ReadAllBytes(inner), File.ReadAllBytes(Path.Combine(r.FolderPath, "inner.zip")));
        Assert.Equal(["送付"], Directory.GetFileSystemEntries(dest).Select(Path.GetFileName)); // the failed try left nothing
    }

    [Fact]
    public async Task Extract_ZipBesideAnotherFile_IsNotUnpacked()
    {
        using var dir = new TempDir();
        var inner = await MakeArchive(dir, ArchivePreset.ZipAes256, "", "inner");
        var note = dir.File("note.txt");
        File.WriteAllText(note, "架空のメモ");
        var zip = await Wrap(dir, [inner, note], "送付");
        var dest = Dest(dir);

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Equal(["inner.zip", "note.txt"], Directory.GetFileSystemEntries(r.FolderPath).Select(Path.GetFileName).Order());
    }

    // An inner ZIP with nothing in it would leave the user an empty folder and no archive: keep the ZIP.
    [Fact]
    public async Task Extract_EmptyInnerZip_KeepsTheInnerZip()
    {
        using var dir = new TempDir();
        var empty = dir.File("empty.zip");
        ZipFile.Open(empty, ZipArchiveMode.Create).Dispose();
        var zip = await Wrap(dir, [empty], "送付");
        var dest = Dest(dir);

        var r = await Job().RunAsync(zip, dest, JobFixture.Pw, null, default);

        Assert.Equal(["empty.zip"], Directory.GetFileSystemEntries(r.FolderPath).Select(Path.GetFileName));
        Assert.Equal(["送付"], Directory.GetFileSystemEntries(dest).Select(Path.GetFileName));
    }
}
