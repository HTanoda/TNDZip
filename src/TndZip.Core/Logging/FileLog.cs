using System.Globalization;
using System.Text;

namespace TndZip.Core.Logging;

public interface IAppLog
{
    /// <summary>利用者に見せるログのフォルダー。</summary>
    string Directory { get; }
    void Info(string module, string message);
    void Error(string module, string message, Exception? ex = null);
}

public sealed class FileLog(string directory, Func<DateTime>? clock = null) : IAppLog
{
    private readonly Func<DateTime> _clock = clock ?? (() => DateTime.Now);
    private static readonly UTF8Encoding Utf8 = new(false);

    public string Directory => directory;

    public static string DefaultDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TNDZip", "logs");

    public void Info(string module, string message) => Write("INFO", module, message, null);

    public void Error(string module, string message, Exception? ex = null) => Write("ERROR", module, message, ex);

    public void DeleteOlderThan(int days)
    {
        try
        {
            var limit = _clock().Date.AddDays(-days);
            foreach (var file in System.IO.Directory.EnumerateFiles(directory, "app-*.log"))
            {
                var stem = Path.GetFileNameWithoutExtension(file)[4..];
                if (DateTime.TryParseExact(stem, "yyyyMMdd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date) && date < limit)
                {
                    try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
        }
        catch { /* ログの掃除でアプリを止めない */ }
    }

    private void Write(string level, string module, string message, Exception? ex)
    {
        try
        {
            var now = _clock();
            var sb = new StringBuilder();
            sb.Append(now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
              .Append(" [").Append(level).Append("] ").Append(module).Append(": ").Append(message).Append('\n');
            // The whole chain: the user-facing outer exception often hides the real cause one level down.
            for (var e = ex; e != null; e = e.InnerException)
            {
                sb.Append(e.GetType().FullName).Append(": ").Append(e.Message).Append('\n');
                if (e.StackTrace != null) sb.Append(e.StackTrace).Append('\n');
                foreach (System.Collections.DictionaryEntry d in e.Data)
                    sb.Append(d.Key).Append(": ").Append(d.Value).Append('\n');
            }
            var path = Path.Combine(directory, "app-" + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");
            System.IO.Directory.CreateDirectory(directory);
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    // FileShare.Read: 書き手は同時に 1 つだけ。FileMode.Append は開いた時点の末尾を覚えるので、
                    // 共有で書くと別のハンドルの行を上書きする。共有違反は待って、やり直す。
                    using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
                    var bytes = Utf8.GetBytes(sb.ToString());
                    fs.Write(bytes, 0, bytes.Length);
                    return;
                }
                // やり直すのは共有違反 (32) とロック違反 (33) だけ。ディスク満杯などで待っても直らない失敗は、すぐあきらめる。
                catch (IOException e) when (attempt < 200 && (e.HResult & 0xFFFF) is 32 or 33) { Thread.Sleep(5); }
            }
        }
        catch { /* ログのせいでアプリを止めない */ }
    }
}
