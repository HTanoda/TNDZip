using System.Text.RegularExpressions;
using TndZip.Core.Passwords;

namespace TndZip.Core.Tests;

public class PasswordRulesTests
{
    [Fact]
    public void Generate_Shape()
    {
        var p = PasswordRules.Generate();
        Assert.Matches(new Regex("^[A-HJ-NP-Za-km-z2-9]{4}(-[A-HJ-NP-Za-km-z2-9]{4}){3}$"), p);
        Assert.True(PasswordRules.IsAllowed(p));
        Assert.Equal(PasswordStrength.Strong, PasswordRules.Strength(p));
    }

    [Fact]
    public void Generate_Differs() =>
        Assert.Equal(100, Enumerable.Range(0, 100).Select(_ => PasswordRules.Generate()).Distinct().Count());

    [Theory]
    [InlineData("Abc-123!", true)]
    [InlineData("", true)]
    [InlineData("ab c", false)]
    [InlineData("パスワード", false)]
    [InlineData("abc\t", false)]
    public void IsAllowed_Cases(string pw, bool expected) =>
        Assert.Equal(expected, PasswordRules.IsAllowed(pw));

    [Theory]
    [InlineData("", PasswordStrength.Empty)]
    [InlineData("abc", PasswordStrength.Weak)]
    [InlineData("abcdefgh", PasswordStrength.Weak)]        // 37 bits
    [InlineData("Abcdefgh1234", PasswordStrength.Fair)]    // 71 bits
    [InlineData("Abcdefgh1234!xyz", PasswordStrength.Strong)]
    public void Strength_Cases(string pw, PasswordStrength expected) =>
        Assert.Equal(expected, PasswordRules.Strength(pw));
}
