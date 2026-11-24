using TndZip.Core.Create;

namespace TndZip.Core.Advice;

public static class AdviceText
{
    public static string PresetLine(ArchivePreset preset, bool hasPassword, bool hideNames)
    {
        if (!hasPassword)
            return preset == ArchivePreset.SevenZip
                ? "パスワードなしで作ります。相手に 7-Zip などが必要です。"
                : "パスワードなしで作ります。誰でも開けます。";
        // Only AES-256 can hide names; for the others the flag is ignored, so the line must not promise it.
        var names = hideNames && preset == ArchivePreset.ZipAes256 ?"中のファイル名は隠れます (ZIP を二重にします)。" : "中のファイル名は見えます。";
        return preset switch
        {
            ArchivePreset.ZipAes256 => "AES-256 の ZIP を作ります。相手に 7-Zip などが必要です。" + names,
            ArchivePreset.ZipCompatible => "Windows の標準機能で開けます。暗号は弱く、解析されるおそれがあります。" + names,
            _ => "7z 形式で、ファイル名も隠し、小さくします。相手に 7-Zip などが必要です。",
        };
    }

    public static bool PresetLineIsWarning(ArchivePreset preset, bool hasPassword) =>
        preset == ArchivePreset.ZipCompatible || !hasPassword;

    public static string ResultCaution(ArchivePreset preset, bool hasPassword)
    {
        if (!hasPassword) return "パスワードはかかっていません。";
        return preset switch
        {
            ArchivePreset.ZipAes256 => "相手に 7-Zip などが必要です。Windows の標準機能では開けません。",
            ArchivePreset.ZipCompatible => "暗号が弱い方式です。重要なファイルには使わないでください。",
            _ => "相手に 7-Zip などが必要です。",
        };
    }

    public static string RecipientGuide(ArchivePreset preset, bool hasPassword, bool hideNames)
    {
        var text = (preset, hasPassword) switch
        {
            (ArchivePreset.ZipAes256, true) =>
                "添付の ZIP ファイルは、AES-256 で暗号化しています。Windows の標準機能では展開できません。7-Zip などの対応ソフトで展開してください。パスワードは別にお知らせします。",
            (ArchivePreset.ZipCompatible, true) =>
                "添付の ZIP ファイルは、パスワードで保護しています。Windows の標準機能で展開できます。パスワードは別にお知らせします。",
            (ArchivePreset.SevenZip, true) =>
                "添付のファイルは、7z 形式で暗号化しています。7-Zip などの対応ソフトで展開してください。パスワードは別にお知らせします。",
            (ArchivePreset.SevenZip, false) =>
                "添付のファイルは 7z 形式です。7-Zip などの対応ソフトで展開してください。",
            _ => "添付の ZIP ファイルは、Windows の標準機能で展開できます。",
        };
        return hideNames ? text + "展開すると ZIP ファイルがもう 1 つ出てきます。それも展開してください。" : text;
    }
}
