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
    [InlineData(Aes, true, false, "AES-256 の ZIP を作ります。相手に 7-Zip などが必要です。中のファイル名は見えます。")]
    [InlineData(Aes, true, true, "AES-256 の ZIP を作ります。相手に 7-Zip などが必要です。中のファイル名は隠れます (ZIP を二重にします)。")]
    [InlineData(Compat, true, false, "Windows の標準機能で開けます。暗号は弱く、解析されるおそれがあります。中のファイル名は見えます。")]
    [InlineData(Compat, true, true, "Windows の標準機能で開けます。暗号は弱く、解析されるおそれがあります。中のファイル名は見えます。")]
    [InlineData(Seven, true, false, "7z 形式で、ファイル名も隠し、小さくします。相手に 7-Zip などが必要です。")]
    [InlineData(Aes, false, false, "パスワードなしで作ります。誰でも開けます。")]
    [InlineData(Compat, false, false, "パスワードなしで作ります。誰でも開けます。")]
    [InlineData(Seven, false, false, "パスワードなしで作ります。相手に 7-Zip などが必要です。")]
    public void PresetLine(ArchivePreset p, bool pw, bool hide, string expected) =>
        Assert.Equal(expected, AdviceText.PresetLine(p, pw, hide));

    [Theory]
    [InlineData(Aes, true, false)]
    [InlineData(Compat, true, true)]
    [InlineData(Seven, true, false)]
    [InlineData(Aes, false, true)]
    [InlineData(Compat, false, true)]
    [InlineData(Seven, false, true)]
    public void PresetLineIsWarning(ArchivePreset p, bool pw, bool expected) =>
        Assert.Equal(expected, AdviceText.PresetLineIsWarning(p, pw));

    [Theory]
    [InlineData(Aes, true, "相手に 7-Zip などが必要です。Windows の標準機能では開けません。")]
    [InlineData(Compat, true, "暗号が弱い方式です。重要なファイルには使わないでください。")]
    [InlineData(Seven, true, "相手に 7-Zip などが必要です。")]
    [InlineData(Aes, false, "パスワードはかかっていません。")]
    [InlineData(Compat, false, "パスワードはかかっていません。")]
    [InlineData(Seven, false, "パスワードはかかっていません。")]
    public void ResultCaution(ArchivePreset p, bool pw, string expected) =>
        Assert.Equal(expected, AdviceText.ResultCaution(p, pw));

    [Theory]
    [InlineData(Aes, true, false, "添付の ZIP ファイルは、AES-256 で暗号化しています。Windows の標準機能では展開できません。7-Zip などの対応ソフトで展開してください。パスワードは別にお知らせします。")]
    [InlineData(Compat, true, false, "添付の ZIP ファイルは、パスワードで保護しています。Windows の標準機能で展開できます。パスワードは別にお知らせします。")]
    [InlineData(Seven, true, false, "添付のファイルは、7z 形式で暗号化しています。7-Zip などの対応ソフトで展開してください。パスワードは別にお知らせします。")]
    [InlineData(Aes, false, false, "添付の ZIP ファイルは、Windows の標準機能で展開できます。")]
    [InlineData(Compat, false, false, "添付の ZIP ファイルは、Windows の標準機能で展開できます。")]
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
