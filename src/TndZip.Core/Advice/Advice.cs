using TndZip.Core.Create;

namespace TndZip.Core.Advice;

public static class AdviceText
{
    public const string NoPasswordHint = "パスワードを入れると、暗号の強さを選べます";

    // Without a password ZipCompatible and ZipAes256 make the same plain ZIP, so they share one text.
    public static string CardTitle(ArchivePreset preset, bool hasPassword) => (preset, hasPassword) switch
    {
        (ArchivePreset.ZipAes256, true) => "強い暗号の ZIP (AES-256)",
        (ArchivePreset.ZipCompatible, true) => "どのパソコンでも開ける ZIP",
        (ArchivePreset.SevenZip, true) => "7z (AES-256、ファイル名も隠す)",
        (ArchivePreset.SevenZip, false) => "7z",
        _ => "ZIP",
    };

    public static string CardDescription(ArchivePreset preset, bool hasPassword) => (preset, hasPassword) switch
    {
        (ArchivePreset.ZipAes256, true) => "相手側に 7-Zip などの展開ソフトが必要です。",
        (ArchivePreset.ZipCompatible, true) => "Windows の「すべて展開」でそのまま開けます。",
        (ArchivePreset.SevenZip, true) => "いちばん安全で、サイズも小さくなります。相手側に 7-Zip などが必要です。",
        (ArchivePreset.SevenZip, false) => "パスワードなし。サイズが小さくなります。相手側に 7-Zip などが必要です。",
        _ => "パスワードなし。どのパソコンでも開けます。",
    };

    public static string? CardWarning(ArchivePreset preset, bool hasPassword) =>
        preset == ArchivePreset.ZipCompatible && hasPassword ? "暗号が弱く、解析されるおそれがあります。" : null;

    /// <summary>The yellow box on the done screen: what to know, and (Body) what to tell the recipient. Null means no box.
    /// The compatible ZIP has none: its weak cipher is warned about when it is chosen, not afterwards.</summary>
    public static (string Title, string Body)? ResultCaution(ArchivePreset preset, bool hasPassword) => (preset, hasPassword) switch
    {
        (_, false) => ("パスワードはかかっていません", ""),
        (ArchivePreset.ZipAes256, true) => ("相手側に展開ソフトが必要です", "Windows の「すべて展開」では開けません。7-Zip などで開くよう伝えてください。"),
        (ArchivePreset.SevenZip, true) => ("相手側に展開ソフトが必要です", "7-Zip などで開くよう伝えてください。"),
        _ => null,
    };

    public static string RecipientGuide(ArchivePreset preset, bool hasPassword, bool hideNames)
    {
        var text = (preset, hasPassword) switch
        {
            (ArchivePreset.ZipAes256, true) =>
                "添付の ZIP ファイルは、AES-256 で暗号化しています。Windows の「すべて展開」では展開できません。7-Zip などの対応ソフトで展開してください。パスワードは別にお知らせします。",
            (ArchivePreset.ZipCompatible, true) =>
                "添付の ZIP ファイルは、パスワードで保護しています。Windows の「すべて展開」で展開できます。パスワードは別にお知らせします。",
            (ArchivePreset.SevenZip, true) =>
                "添付のファイルは、7z 形式で暗号化しています。7-Zip などの対応ソフトで展開してください。パスワードは別にお知らせします。",
            (ArchivePreset.SevenZip, false) =>
                "添付のファイルは 7z 形式です。7-Zip などの対応ソフトで展開してください。",
            _ => "添付の ZIP ファイルは、Windows の「すべて展開」で展開できます。",
        };
        return hideNames ? text + "展開すると ZIP ファイルがもう 1 つ出てきます。それも展開してください。" : text;
    }
}
