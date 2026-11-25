using TndZip.Core.Logging;

namespace TndZip.Core.Ui;

public interface IUiServices
{
    void CopySecret(string text);                 // クリップボード。履歴とクラウドに残さない
    void CopyText(string text);
    string? PickSavePath(string suggestedPath);   // 取り消しは null
    string? PickFolder(string initialFolder);
    string? PickArchive();                        // 展開する書庫を選ぶ。取り消しは null
    IReadOnlyList<string>? PickFiles();           // 圧縮するファイルを選ぶ (複数)。取り消しは null
    void RevealFile(string path);                 // エクスプローラーで、そのファイルを選んだ状態で開く
    void OpenFolder(string path);
    void Post(Action action);                     // UI のスレッドで走らせる
}

/// <summary>Reports from any thread; the handler decides where to run (the view models go through IUiServices.Post).</summary>
internal sealed class ActionProgress<T>(Action<T> handler) : IProgress<T>
{
    public void Report(T value) => handler(value);
}

internal static class UiErrors
{
    /// <summary>User-facing text for a failure, and the log entry. Never shows a stack trace.</summary>
    public static string Describe(IAppLog log, string module, string verb, Exception ex)
    {
        log.Error(module, verb + "に失敗しました", ex);
        var tail = "詳細はログ (" + log.Directory + ") を確認してください。";
        return ex is UserFacingException ? ex.Message + " " + tail : verb + "に失敗しました。" + tail;
    }
}
