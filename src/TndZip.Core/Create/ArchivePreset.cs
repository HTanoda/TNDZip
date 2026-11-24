namespace TndZip.Core.Create;

public enum ArchivePreset { ZipAes256, ZipCompatible, SevenZip }

/// <summary>Password "" means no password.</summary>
public sealed record CreateOptions(IReadOnlyList<string> InputPaths, string OutputPath,
    ArchivePreset Preset, string Password, bool HideNames);

public static class PresetArgs
{
    public static string Extension(ArchivePreset preset) =>
        preset == ArchivePreset.SevenZip ? ".7z" : ".zip";

    public static IReadOnlyList<string> For(ArchivePreset preset, bool hasPassword) => preset switch
    {
        ArchivePreset.ZipAes256 => Zip(hasPassword ? "-mem=AES256" : null),
        ArchivePreset.ZipCompatible => Zip(hasPassword ? "-mem=ZipCrypto" : null),
        ArchivePreset.SevenZip => hasPassword
            ? ["a", "-t7z", "-mx=9", "-mhe=on", "-p"]
            : ["a", "-t7z", "-mx=9"],
        _ => throw new ArgumentOutOfRangeException(nameof(preset)),
    };

    public static IReadOnlyList<string> ForOuterOfHiddenNames(ArchivePreset preset) => preset switch
    {
        ArchivePreset.ZipAes256 => ["a", "-tzip", "-mx=0", "-mcu=on", "-mem=AES256", "-p"],
        // ZipCrypto is not used for the outer ZIP: its stored (-mx=0) content starts with a known ZIP header, which allows a known-plaintext attack.
        _ => throw new ArgumentException("ファイル名を隠せるのは AES-256 の ZIP だけです。", nameof(preset)),
    };

    public static string ExpectedMethodMarker(ArchivePreset preset) => preset switch
    {
        ArchivePreset.ZipAes256 => "AES-256",
        ArchivePreset.ZipCompatible => "ZipCrypto",
        ArchivePreset.SevenZip => "7zAES",
        _ => throw new ArgumentOutOfRangeException(nameof(preset)),
    };

    static string[] Zip(string? mem) => mem is null
        ? ["a", "-tzip", "-mm=Deflate", "-mx=5", "-mcu=on"]
        : ["a", "-tzip", "-mm=Deflate", "-mx=5", "-mcu=on", mem, "-p"];
}
