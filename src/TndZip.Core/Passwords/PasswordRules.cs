using System.Security.Cryptography;

namespace TndZip.Core.Passwords;

public enum PasswordStrength { Empty, Weak, Fair, Strong }

public static class PasswordRules
{
    const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    public static string Generate()
    {
        var chars = new char[19];
        for (var i = 0; i < 16; i++)
            chars[i + i / 4] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        for (var i = 4; i < 19; i += 5) chars[i] = '-';
        return new string(chars);
    }

    public static bool IsAllowed(string password) => password.All(c => c >= 0x21 && c <= 0x7E);

    public static PasswordStrength Strength(string password)
    {
        if (password.Length == 0) return PasswordStrength.Empty;
        var pool = 0;
        if (password.Any(char.IsAsciiLetterLower)) pool += 26;
        if (password.Any(char.IsAsciiLetterUpper)) pool += 26;
        if (password.Any(char.IsAsciiDigit)) pool += 10;
        if (password.Any(c => !char.IsAsciiLetterOrDigit(c))) pool += 32;
        var bits = password.Length * Math.Log2(pool);
        if (password.Length < 8 || bits < 50) return PasswordStrength.Weak;
        return bits < 80 ? PasswordStrength.Fair : PasswordStrength.Strong;
    }
}
