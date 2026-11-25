namespace TndZip.Core.Ui;

public static class PathText
{
    /// <summary>Shortens a long full path for one line by leaving out folders in the middle: the root and up to two folders, "…", then the last two parts.
    /// The end of a path is the part the user needs, and TextTrimming can only cut the end. A full-width character counts as two columns.
    /// When that is still too long, folders at the start go first; then the last two parts become one, and the start comes back as far as it fits.</summary>
    public static string MiddleEllipsis(string path, int maxColumns)
    {
        if (Columns(path) <= maxColumns) return path;
        var root = Path.GetPathRoot(path) ?? "";
        if (root.Length == 0) return path;
        var parts = path[root.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var prefix = root.TrimEnd('\\') + '\\';

        var shortened = path;
        foreach (var (head, tail) in new[] { (2, 2), (1, 2), (0, 2), (2, 1), (1, 1), (0, 1) })
        {
            if (head + tail >= parts.Length) continue; // nothing would be left out
            shortened = prefix + string.Concat(parts[..head].Select(p => p + '\\')) + "…\\" + string.Join('\\', parts[^tail..]);
            if (Columns(shortened) <= maxColumns) break;
        }
        return shortened;
    }

    static int Columns(string text) => text.Sum(c => c < 0x2E80 ? 1 : 2);
}
