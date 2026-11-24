namespace TndZip.Core.SevenZip;

public sealed record ArchiveEntry(string Path, bool IsFolder, long Size, bool Encrypted, string Method);

/// <summary>Reads the output of "7z l -slt" (design 5.2). Entries follow the first "----------" line, one blank-line-separated block each.</summary>
public sealed record ArchiveListing(IReadOnlyList<ArchiveEntry> Entries, IReadOnlyList<string> AllMethods)
{
    public int FileCount => Entries.Count(e => !e.IsFolder);

    public bool HasEncrypted => Entries.Any(e => e.Encrypted);

    public static ArchiveListing Parse(string output)
    {
        var entries = new List<ArchiveEntry>();
        var methods = new List<string>();
        var inEntries = false;
        Dictionary<string, string> block = [];

        void Flush()
        {
            if (inEntries && block.TryGetValue("Path", out var path))
            {
                block.TryGetValue("Attributes", out var attr);
                block.TryGetValue("Size", out var size);
                block.TryGetValue("Encrypted", out var enc);
                block.TryGetValue("Method", out var method);
                entries.Add(new ArchiveEntry(path, attr is not null && attr.Split(' ')[0].Contains('D'), // 7-Zip writes "R H S D A" in that order, e.g. "RD"
                    long.TryParse(size, out var s) ? s : 0, enc == "+", method ?? ""));
            }
            block = [];
        }

        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line == "----------") { Flush(); inEntries = true; continue; }
            if (line.Length == 0) { Flush(); continue; }
            var i = line.IndexOf(" = ", StringComparison.Ordinal);
            if (i < 0) continue;
            var key = line[..i];
            var value = line[(i + 3)..];
            block[key] = value;
            if (key == "Method") methods.Add(value);
        }
        Flush();
        return new ArchiveListing(entries, methods);
    }
}
