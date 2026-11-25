using TndZip.Core.Ui;

namespace TndZip.Core.Tests;

public class PathTextTests
{
    const string Long = @"C:\Users\someone\AppData\Local\Temp\TndZipShots\abc";

    [Fact]
    public void ShortPath_IsKept() =>
        Assert.Equal(@"C:\work\out", PathText.MiddleEllipsis(@"C:\work\out", 40));

    // Fewer folders are kept at the start as the room shrinks; the end of the path stays to the last.
    [Theory]
    [InlineData(40, @"C:\Users\someone\…\TndZipShots\abc")]
    [InlineData(30, @"C:\Users\…\TndZipShots\abc")]
    [InlineData(22, @"C:\…\TndZipShots\abc")]
    [InlineData(10, @"C:\…\abc")]
    [InlineData(3, @"C:\…\abc")] // nothing fits: the shortest form is returned and the control trims the rest
    public void LongPath_LeavesOutTheMiddle(int columns, string expected) =>
        Assert.Equal(expected, PathText.MiddleEllipsis(Long, columns));

    // A long folder just above the last part: two parts at the end do not fit, so one is kept and the start comes back.
    [Theory]
    [InlineData(34, @"C:\Users\someone\…\docs")]
    [InlineData(20, @"C:\Users\…\docs")]
    public void LongSecondToLastPart_KeepsOnlyTheLast(int columns, string expected) =>
        Assert.Equal(expected, PathText.MiddleEllipsis(@"C:\Users\someone\work\0123456789abcdef0123456789abcdef\docs", columns));

    [Fact]
    public void FullWidthCharacters_CountAsTwoColumns()
    {
        var path = @"C:\架空\資料\図面\送付";  // 3 + 4 × 4 names + 3 separators = 22 columns
        Assert.Equal(path, PathText.MiddleEllipsis(path, 22));
        Assert.Equal(@"C:\架空\…\図面\送付", PathText.MiddleEllipsis(path, 21));
    }

    [Fact]
    public void UncPath_KeepsServerAndShare() =>
        Assert.Equal(@"\\server\share\…\d\e", PathText.MiddleEllipsis(@"\\server\share\a\b\c\d\e", 20));

    [Fact]
    public void TwoParts_OnlyTheLastIsKept() =>
        Assert.Equal(@"C:\…\a-long-file-name.txt", PathText.MiddleEllipsis(@"C:\a-long-folder-name\a-long-file-name.txt", 30));
}
