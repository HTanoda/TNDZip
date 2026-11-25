using TndZip.Core.Advice;
using TndZip.Core.Create;

namespace TndZip.Core.Tests;

public class AdviceTests
{
    const ArchivePreset Aes = ArchivePreset.ZipAes256;
    const ArchivePreset Compat = ArchivePreset.ZipCompatible;
    const ArchivePreset Seven = ArchivePreset.SevenZip;
    const string Hidden = "展開すると ZIP ファイルがもう 1 つ出てきます。それも展開してください。";

    [Theory]
    [InlineData(Aes, true, "強い暗号の ZIP (AES-256)")]
    [InlineData(Compat, true, "どのパソコンでも開ける ZIP")]
    [InlineData(Seven, true, "7z (AES-256、ファイル名も隠す)")]
    [InlineData(Aes, false, "ZIP")]
    [InlineData(Compat, false, "ZIP")]
    [InlineData(Seven, false, "7z")]
    public void CardTitle(ArchivePreset p, bool pw, string expected) =>
        Assert.Equal(expected, AdviceText.CardTitle(p, pw));

    [Theory]
    [InlineData(Aes, true, "相手側に 7-Zip などの展開ソフトが必要です。")]
    [InlineData(Compat, true, "Windows の「すべて展開」でそのまま開けます。")]
    [InlineData(Seven, true, "いちばん安全で、サイズも小さくなります。相手側に 7-Zip などが必要です。")]
    [InlineData(Aes, false, "パスワードなし。どのパソコンでも開けます。")]
    [InlineData(Compat, false, "パスワードなし。どのパソコンでも開けます。")]
    [InlineData(Seven, false, "パスワードなし。サイズが小さくなります。相手側に 7-Zip などが必要です。")]
    public void CardDescription(ArchivePreset p, bool pw, string expected) =>
        Assert.Equal(expected, AdviceText.CardDescription(p, pw));

    [Theory]
    [InlineData(Aes, true, null)]
    [InlineData(Compat, true, "暗号が弱く、解析されるおそれがあります。")]
    [InlineData(Seven, true, null)]
    [InlineData(Aes, false, null)]
    [InlineData(Compat, false, null)]
    [InlineData(Seven, false, null)]
    public void CardWarning(ArchivePreset p, bool pw, string? expected) =>
        Assert.Equal(expected, AdviceText.CardWarning(p, pw));

    [Fact]
    public void NoPasswordHint_Text() =>
        Assert.Equal("パスワードを入れると、暗号の強さを選べます", AdviceText.NoPasswordHint);

    [Theory]
    [InlineData(Aes, true, "相手側に展開ソフトが必要です", "Windows の「すべて展開」では開けません。7-Zip などで開くよう伝えてください。")]
    [InlineData(Seven, true, "相手側に展開ソフトが必要です", "7-Zip などで開くよう伝えてください。")]
    [InlineData(Aes, false, "パスワードはかかっていません", "")]
    [InlineData(Compat, false, "パスワードはかかっていません", "")]
    [InlineData(Seven, false, "パスワードはかかっていません", "")]
    public void ResultCaution(ArchivePreset p, bool pw, string title, string body) =>
        Assert.Equal((title, body), AdviceText.ResultCaution(p, pw));

    // The weak cipher is warned about on the card when it is chosen; the done screen has no box for it.
    [Fact]
    public void ResultCaution_CompatibleWithPassword_HasNone() =>
        Assert.Null(AdviceText.ResultCaution(Compat, true));

    [Theory]
    [InlineData(Aes, true, false, "添付の ZIP ファイルは、AES-256 で暗号化しています。Windows の「すべて展開」では展開できません。7-Zip などの対応ソフトで展開してください。パスワードは別にお知らせします。")]
    [InlineData(Compat, true, false, "添付の ZIP ファイルは、パスワードで保護しています。Windows の「すべて展開」で展開できます。パスワードは別にお知らせします。")]
    [InlineData(Seven, true, false, "添付のファイルは、7z 形式で暗号化しています。7-Zip などの対応ソフトで展開してください。パスワードは別にお知らせします。")]
    [InlineData(Aes, false, false, "添付の ZIP ファイルは、Windows の「すべて展開」で展開できます。")]
    [InlineData(Compat, false, false, "添付の ZIP ファイルは、Windows の「すべて展開」で展開できます。")]
    [InlineData(Seven, false, false, "添付のファイルは 7z 形式です。7-Zip などの対応ソフトで展開してください。")]
    public void RecipientGuide(ArchivePreset p, bool pw, bool hide, string expected) =>
        Assert.Equal(expected, AdviceText.RecipientGuide(p, pw, hide));

    [Fact]
    public void RecipientGuide_Hidden_AppendsLine()
    {
        var plain = AdviceText.RecipientGuide(Aes, true, false);
        Assert.Equal(plain + Hidden, AdviceText.RecipientGuide(Aes, true, true));
    }
}
