using System.Globalization;
using System.Windows;
using System.Windows.Data;
using TndZip.Core.Passwords;
using TndZip.Core.Ui;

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

/// <summary>Splits a path for display: "name" is the file name, "folder" is the folder, "short" is the whole path.
/// The last two leave out the middle when long (the column counts fit the windows' widths). Empty path gives an explanation on the "name" line.</summary>
public sealed class PathPart : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var path = value as string ?? "";
        // No destination could be decided: say so on the first line instead of leaving both lines blank.
        // (Short enough for the band at the bottom of the create window, under its "保存先" label.)
        if (path.Length == 0) return (string)parameter == "name" ? "「変更…」で選んでください。" : "";
        return (string)parameter switch
        {
            "name" => Path.GetFileName(path),
            "short" => PathText.MiddleEllipsis(path, 44),
            _ => PathText.MiddleEllipsis(Path.GetDirectoryName(path) ?? "", 34),
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>PasswordStrength to the brush of one segment of the meter (ConverterParameter "1", "2" or "3") or to a label ("text"; empty for no password).
/// Weak fills one segment, fair two, strong three, in the meaning color of that level; the label always goes with them.</summary>
public sealed class StrengthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var level = value switch { PasswordStrength.Weak => 1, PasswordStrength.Fair => 2, PasswordStrength.Strong => 3, _ => 0 };
        if ((string)parameter == "text")
            return level switch { 1 => "強度：弱い", 2 => "強度：普通", 3 => "強度：強い", _ => "" };
        var segment = int.Parse((string)parameter, CultureInfo.InvariantCulture);
        return Application.Current.FindResource(
            segment > level ? "ControlStrongStrokeColorDisabledBrush"
            : level switch { 1 => "SystemFillColorCriticalBrush", 2 => "SystemFillColorCautionBrush", _ => "SystemFillColorSuccessBrush" });
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
