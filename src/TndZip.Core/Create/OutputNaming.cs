namespace TndZip.Core.Create;

public static class OutputNaming
{
    public static string DefaultArchivePath(IReadOnlyList<string> inputPaths, ArchivePreset preset)
    {
        var first = Path.TrimEndingDirectorySeparator(inputPaths[0]);
        var parent = Path.GetDirectoryName(first);
        string name;
        if (parent is null)
        {
            // A drive root has no parent: the archive goes into the root itself.
            parent = first;
            name = "archive";
        }
        else if (inputPaths.Count > 1)
        {
            name = Path.GetFileName(parent);
            if (name.Length == 0) name = "archive";
        }
        else
        {
            name = GetAttributes(first)!.Value.HasFlag(FileAttributes.Directory)
                ? Path.GetFileName(first)
                : Path.GetFileNameWithoutExtension(first);
            // ".gitignore" has no stem; keep the whole name so the archive is not just ".zip".
            if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileName(first);
        }
        return Path.Combine(parent, name + PresetArgs.Extension(preset));
    }

    public static string MakeUnique(string desiredPath)
    {
        desiredPath = Path.TrimEndingDirectorySeparator(desiredPath);
        var attrs = GetAttributes(desiredPath);
        if (attrs is null) return desiredPath;
        // A folder keeps its whole name ("a.2026"); a file gets the number before its extension.
        var isDir = attrs.Value.HasFlag(FileAttributes.Directory);
        var stem = isDir ? desiredPath : Path.ChangeExtension(desiredPath, null);
        var ext = isDir ? "" : Path.GetExtension(desiredPath);
        for (var n = 2; ; n++)
        {
            var candidate = $"{stem} ({n}){ext}";
            if (GetAttributes(candidate) is null) return candidate;
        }
    }

    public static string ExtractFolderName(string archivePath)
    {
        var name = Path.GetFileNameWithoutExtension(archivePath);
        if (name.EndsWith(".tar", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        // ".zip" or ".tar.gz" leaves nothing; an empty name would put the result outside the destination.
        if (!string.IsNullOrWhiteSpace(name)) return name;
        var whole = Path.GetFileName(archivePath);
        return string.IsNullOrWhiteSpace(whole) ? "archive" : whole;
    }

    // Only "not found" means absent; any other failure (unreachable share, access denied) propagates.
    static FileAttributes? GetAttributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }
}
