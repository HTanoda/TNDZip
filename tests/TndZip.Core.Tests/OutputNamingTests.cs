using TndZip.Core.Create;

namespace TndZip.Core.Tests;

public class OutputNamingTests
{
    [Fact]
    public void DefaultArchivePath_SingleFile()
    {
        using var t = new TempDir();
        var f = t.File("見積書_第2版.xlsx");
        File.WriteAllText(f, "x");
        Assert.Equal(t.File("見積書_第2版.zip"),
            OutputNaming.DefaultArchivePath([f], ArchivePreset.ZipAes256));
    }

    [Fact]
    public void DefaultArchivePath_SingleFolder()
    {
        using var t = new TempDir();
        var d = t.File("図面");
        Directory.CreateDirectory(d);
        Assert.Equal(t.File("図面.zip"),
            OutputNaming.DefaultArchivePath([d], ArchivePreset.ZipCompatible));
    }

    [Theory]
    [InlineData(ArchivePreset.ZipAes256, ".zip")]
    [InlineData(ArchivePreset.SevenZip, ".7z")]
    public void DefaultArchivePath_Multiple(ArchivePreset preset, string ext)
    {
        using var t = new TempDir();
        Directory.CreateDirectory(t.File("送付"));
        var a = t.File(Path.Combine("送付", "a.txt"));
        var b = t.File(Path.Combine("送付", "b.txt"));
        File.WriteAllText(a, "a");
        File.WriteAllText(b, "b");
        Assert.Equal(t.File(Path.Combine("送付", "送付" + ext)),
            OutputNaming.DefaultArchivePath([a, b], preset));
    }

    [Fact]
    public void MakeUnique_File()
    {
        using var t = new TempDir();
        var x = t.File("x.zip");
        Assert.Equal(x, OutputNaming.MakeUnique(x));
        File.WriteAllText(x, "1");
        File.WriteAllText(t.File("x (2).zip"), "2");
        Assert.Equal(t.File("x (3).zip"), OutputNaming.MakeUnique(x));
    }

    [Fact]
    public void MakeUnique_Folder()
    {
        using var t = new TempDir();
        var x = t.File("x");
        Directory.CreateDirectory(x);
        Assert.Equal(t.File("x (2)"), OutputNaming.MakeUnique(x));
    }

    [Fact]
    public void DefaultArchivePath_DotFile()
    {
        using var t = new TempDir();
        var f = t.File(".gitignore");
        File.WriteAllText(f, "x");
        Assert.Equal(t.File(".gitignore.zip"), OutputNaming.DefaultArchivePath([f], ArchivePreset.ZipAes256));
    }

    [Fact]
    public void DefaultArchivePath_DriveRoot()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        Assert.Equal(Path.Combine(root, "archive.zip"), OutputNaming.DefaultArchivePath([root], ArchivePreset.ZipAes256));
    }

    [Fact]
    public void MakeUnique_TrailingSeparator()
    {
        using var t = new TempDir();
        var x = t.File("x");
        Directory.CreateDirectory(x);
        Assert.Equal(t.File("x (2)"), OutputNaming.MakeUnique(x + Path.DirectorySeparatorChar));
        Assert.Equal(t.File("x (2)"), OutputNaming.MakeUnique(x + "/"));
    }

    [Theory]
    [InlineData(".zip", ".zip")]
    [InlineData(".tar.gz", ".tar.gz")]
    [InlineData(".7z", ".7z")]
    public void ExtractFolderName_EmptyStem_FallsBack(string file, string expected) =>
        Assert.Equal(expected, OutputNaming.ExtractFolderName(Path.Combine("C:\\temp", file)));

    [Theory]
    [InlineData("a.zip", "a")]
    [InlineData("a.7z", "a")]
    [InlineData("a.tar.gz", "a")]
    [InlineData("a.tgz", "a")]
    [InlineData("報告.2026.zip", "報告.2026")]
    public void ExtractFolderName_Cases(string file, string expected) =>
        Assert.Equal(expected, OutputNaming.ExtractFolderName(Path.Combine("C:\\temp", file)));
}
