using TndZip.Core.Create;

namespace TndZip.Core.Tests;

public class PresetArgsTests
{
    [Theory]
    [InlineData(ArchivePreset.ZipAes256, "a -tzip -mm=Deflate -mx=5 -mcu=on -mem=AES256 -p")]
    [InlineData(ArchivePreset.ZipCompatible, "a -tzip -mm=Deflate -mx=5 -mcu=on -mem=ZipCrypto -p")]
    [InlineData(ArchivePreset.SevenZip, "a -t7z -mx=9 -mhe=on -p")]
    public void For_WithPassword(ArchivePreset preset, string expected) =>
        Assert.Equal(expected, string.Join(' ', PresetArgs.For(preset, true)));

    [Fact]
    public void For_ZipAes256_WithPassword() =>
        Assert.Equal(
            ["a", "-tzip", "-mm=Deflate", "-mx=5", "-mcu=on", "-mem=AES256", "-p"],
            PresetArgs.For(ArchivePreset.ZipAes256, true));

    [Theory]
    [InlineData(ArchivePreset.ZipAes256, "a -tzip -mm=Deflate -mx=5 -mcu=on")]
    [InlineData(ArchivePreset.ZipCompatible, "a -tzip -mm=Deflate -mx=5 -mcu=on")]
    [InlineData(ArchivePreset.SevenZip, "a -t7z -mx=9")]
    public void For_NoPassword_HasNoEncryptionArgs(ArchivePreset preset, string expected)
    {
        var args = PresetArgs.For(preset, false);
        Assert.Equal(expected, string.Join(' ', args));
        Assert.DoesNotContain(args, a => a.StartsWith("-p") || a.StartsWith("-mem=") || a.StartsWith("-mhe="));
    }

    [Fact]
    public void ForOuterOfHiddenNames_Aes256() =>
        Assert.Equal("a -tzip -mx=0 -mcu=on -mem=AES256 -p",
            string.Join(' ', PresetArgs.ForOuterOfHiddenNames(ArchivePreset.ZipAes256)));

    [Fact]
    public void ForOuterOfHiddenNames_ZipCompatible_Throws() =>
        Assert.Throws<ArgumentException>(() => PresetArgs.ForOuterOfHiddenNames(ArchivePreset.ZipCompatible));

    [Fact]
    public void ForOuterOfHiddenNames_SevenZip_Throws() =>
        Assert.Throws<ArgumentException>(() => PresetArgs.ForOuterOfHiddenNames(ArchivePreset.SevenZip));

    [Theory]
    [InlineData(ArchivePreset.ZipAes256, ".zip", "AES-256")]
    [InlineData(ArchivePreset.ZipCompatible, ".zip", "ZipCrypto")]
    [InlineData(ArchivePreset.SevenZip, ".7z", "7zAES")]
    public void ExtensionAndMarker(ArchivePreset preset, string ext, string marker)
    {
        Assert.Equal(ext, PresetArgs.Extension(preset));
        Assert.Equal(marker, PresetArgs.ExpectedMethodMarker(preset));
    }
}
