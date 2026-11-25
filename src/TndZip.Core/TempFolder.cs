using System.Security.Cryptography;

namespace TndZip.Core;

/// <summary>The ".tndzip-NNNNNNNN" work folder next to the final output (design 6.4 and 7).</summary>
internal static class TempFolder
{
    // shortcut: an 8-digit random name can collide (1 in 10^8), then the two runs share a folder; acceptable for a desktop tool.
    public static string Create(string parent, string failMessage)
    {
        var path = Path.Combine(parent, ".tndzip-" + RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8"));
        try { Directory.CreateDirectory(path); }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            throw new UserFacingException(failMessage, e);
        }
        return path;
    }

    // Never throws (it runs where the original exception must survive). Returns false when the folder is still there.
    public static async Task<bool> DeleteAsync(string path)
    {
        for (var i = 0; i < 5; i++)
        {
            try
            {
                ClearAttributes(path); // Directory.Delete fails on read-only items, which 7-Zip restores from the archive
                Directory.Delete(path, true);
                return true;
            }
            catch (DirectoryNotFoundException) { return true; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(100); // antivirus or a just-killed process may still hold a handle
            }
        }
        return false;
    }

    // Another program (antivirus, the search indexer) may have a just-written file open. Windows then refuses to
    // rename that file, or any folder above it ("Access to the path ... is denied"), until the program lets go.
    // Retries for up to `wait`. Returns null when moved, or the last refusal when the wait ran out.
    // A refusal while `target` exists is a name clash, not a held file: it is thrown for the caller to report.
    public static async Task<Exception?> MoveAsync(Action move, string target, TimeSpan wait, CancellationToken ct)
    {
        var until = DateTime.UtcNow + wait;
        while (true)
        {
            try { move(); return null; }
            // Only "in use" refusals are worth waiting for: access denied (5), sharing violation (32), lock violation (33).
            // Anything else (path too long, source gone) fails at once with its own error.
            catch (Exception e) when (e is UnauthorizedAccessException
                                      || e is IOException && (e.HResult & 0xFFFF) is 5 or 32 or 33)
            {
                if (PathExists(target)) throw;
                if (DateTime.UtcNow >= until) return e;
            }
            await Task.Delay(250, ct);
        }
    }

    // For a failure exit: the original exception wins, and a folder that could not be removed is recorded on it (Data["cleanup"]) for the log.
    public static async Task DeleteAfterFailureAsync(string path, Exception original)
    {
        if (!await DeleteAsync(path)) original.Data["cleanup"] = path;
    }

    // Only "not found" means absent; any other failure is treated as present (the caller then reports it).
    public static bool PathExists(string path)
    {
        try { File.GetAttributes(path); return true; }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return false; }
        catch { return true; }
    }

    static void ClearAttributes(string path)
    {
        // Skip reparse points (links, junctions): neither they nor what they point to belong to this folder.
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = true,
        };
        foreach (var p in Directory.EnumerateFileSystemEntries(path, "*", options))
            File.SetAttributes(p, Directory.Exists(p) ? FileAttributes.Directory : FileAttributes.Normal);
        File.SetAttributes(path, FileAttributes.Directory);
    }
}
