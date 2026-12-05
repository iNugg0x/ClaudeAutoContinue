using System.IO;

namespace ClaudeAutoContinue.Services;

/// <summary>Todos os ficheiros locais da aplicação (nada sai do computador).</summary>
internal static class AppPaths
{
    public static readonly string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeAutoContinue");

    public static readonly string QueuePath = Path.Combine(DataDir, "queue.json");
    public static readonly string SettingsPath = Path.Combine(DataDir, "settings.json");
    public static readonly string HistoryPath = Path.Combine(DataDir, "history.jsonl");
    public static readonly string LedgerPath = Path.Combine(DataDir, "sent-ledger.jsonl");
    public static readonly string TemplatesPath = Path.Combine(DataDir, "templates.json");
    public static readonly string AttachmentsDir = Path.Combine(DataDir, "attachments");
    public static readonly string ControlPath = Path.Combine(DataDir, "control.json");

    public static readonly string WatcherLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "claude-ac", "resume-watcher.log");

    public static void EnsureDirs()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(AttachmentsDir);
    }
}
