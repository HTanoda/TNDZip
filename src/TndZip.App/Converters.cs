using System.Globalization;
using System.Windows;
using System.Windows.Data;
using TndZip.Core.Passwords;

namespace TndZip.App;

/// <summary>Compares an enum value with the name in ConverterParameter. To bool (radio buttons, both ways) or to Visibility (stage panels).</summary>
public sealed class EnumIs : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var same = string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal);
        return targetType == typeof(Visibility) ? (same ? Visibility.Visible : Visibility.Collapsed) : same;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Enum.Parse(targetType, (string)parameter) : Binding.DoNothing;
}

/// <summary>Splits a path for display: "name" is the file name, "folder" is the folder. Empty path gives an explanation on the "name" line.</summary>
public sealed class PathPart : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var path = value as string ?? "";
        // No destination could be decided: say so on the first line instead of leaving both lines blank.
        if (path.Length == 0) return (string)parameter == "name" ? "保存先を決められません。「変更」で選んでください。" : "";
        return (string)parameter == "name" ? Path.GetFileName(path) : Path.GetDirectoryName(path) ?? "";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>PasswordStrength to a bar value (ConverterParameter "bar") or to a label ("text"; empty for no password).</summary>
public sealed class StrengthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var s = value is PasswordStrength p ? p : PasswordStrength.Empty;
        if ((string)parameter == "bar")
            return s switch { PasswordStrength.Weak => 25.0, PasswordStrength.Fair => 60.0, PasswordStrength.Strong => 100.0, _ => 0.0 };
        return s switch { PasswordStrength.Weak => "強さ: 弱い", PasswordStrength.Fair => "強さ: ふつう", PasswordStrength.Strong => "強さ: 強い", _ => "" };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
