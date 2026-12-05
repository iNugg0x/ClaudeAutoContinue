using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClaudeAutoContinue.Services;

/// <summary>Estados da fila. Os valores em português são os já usados pelo motor PowerShell.</summary>
internal static class QueueStatus
{
    public const string Waiting = "À espera";
    public const string Sending = "A enviar";
    public const string Sent = "Enviada";
    public const string Error = "Erro — confirmar manualmente";
    public const string Uncertain = "Incerta — confirmar";

    public static string Display(string status) => status switch
    {
        Waiting => Loc.T("qs.waiting"),
        Sending => Loc.T("qs.sending"),
        Sent => Loc.T("qs.sent"),
        Error => Loc.T("qs.error"),
        Uncertain => Loc.T("qs.uncertain"),
        _ => status
    };
}

internal static class JsonOpts
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static readonly JsonSerializerOptions Compact = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}

public sealed class QueueEntry : INotifyPropertyChanged
{
    private string _status = QueueStatus.Waiting;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public List<string> Files { get; set; } = new();
    public string Status
    {
        get => _status;
        set { if (_status == value) return; _status = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusDisplay)); }
    }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset? SentAt { get; set; }
    public int Attempts { get; set; }
    public string? Error { get; set; }

    [JsonIgnore] public string StatusDisplay => QueueStatus.Display(Status);
    [JsonIgnore] public string Preview => string.IsNullOrWhiteSpace(Text) ? Loc.T("q.attonly") : (Text.Length > 90 ? Text[..90] + "…" : Text);
    [JsonIgnore] public string Detail => Loc.T("q.files", Files.Count, CreatedAt.LocalDateTime.ToString("dd/MM HH:mm"));

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class HistoryEntry
{
    public string Time { get; set; } = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss");
    public string MessageId { get; set; } = "";
    /// <summary>Queued, SendAttempt, Sent, Error, Uncertain, Resolved, Removed, Click, Limit, Info</summary>
    public string Event { get; set; } = "Info";
    /// <summary>Manual (iniciado pelo utilizador) ou Auto (iniciado pela monitorização).</summary>
    public string Origin { get; set; } = "Auto";
    public string Result { get; set; } = "";
    public int Attempt { get; set; }
    public string Text { get; set; } = "";
    public List<string> Files { get; set; } = new();
    public string Detail { get; set; } = "";

    // Versões traduzidas (só para mostrar; o ficheiro continua a guardar os valores originais).
    [JsonIgnore] public string EventDisplay => Loc.Has("e." + Event) ? Loc.T("e." + Event) : Event;
    [JsonIgnore] public string OriginDisplay => Loc.Has("o." + Origin) ? Loc.T("o." + Origin) : Origin;
    [JsonIgnore] public string ResultDisplay => Loc.Data(Result);
    [JsonIgnore] public string DetailDisplay => Loc.Data(Detail);

    [JsonIgnore] public string ShortId => MessageId.Length > 8 ? MessageId[..8] : MessageId;
    [JsonIgnore] public string Preview
    {
        get
        {
            var source = string.IsNullOrWhiteSpace(Text) ? Loc.Data(Detail ?? "") : Text;
            var t = source.Replace('\r', ' ').Replace('\n', ' ');
            return t.Length > 70 ? t[..70] + "…" : t;
        }
    }
    [JsonIgnore] public string FilesText => Files.Count == 0 ? "" : string.Join("; ", Files.Select(Path.GetFileName));
}

public sealed class MessageTemplate
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Text { get; set; } = "";
    [JsonIgnore] public string Preview
    {
        get
        {
            var t = (Text ?? "").Replace('\r', ' ').Replace('\n', ' ');
            return t.Length > 80 ? t[..80] + "…" : t;
        }
    }
}

public sealed class NotificationOptions
{
    public bool LimitReset { get; set; } = true;
    public bool MessageSent { get; set; } = true;
    public bool ResponseFinished { get; set; } = true;
    public bool Error { get; set; } = true;
}

public sealed class HotkeyOptions
{
    public string Pause { get; set; } = "Ctrl+Alt+Shift+P";
    public string Resume { get; set; } = "Ctrl+Alt+Shift+R";
    public string ToggleWindow { get; set; } = "Ctrl+Alt+Shift+H";
    public string ToggleAutoSend { get; set; } = "Ctrl+Alt+Shift+A";
    public string StopAll { get; set; } = "Ctrl+Alt+Shift+X";
}

public sealed class AppSettings
{
    public string Language { get; set; } = "en";
    public string Theme { get; set; } = "black";
    public bool LaunchAtStartup { get; set; }
    public bool LaunchClaudeDesktopAtStartup { get; set; }
    /// <summary>AppUserModelID do Claude Desktop (Microsoft Store), descoberto com Get-StartApps.</summary>
    public string? ClaudeAppUserModelId { get; set; }
    /// <summary>Minimiza a janela do Claude Desktop depois de o iniciar com o Windows.</summary>
    public bool MinimizeClaudeOnLaunch { get; set; } = true;

    public bool MonitoringWasActive { get; set; }
    public bool MonitoringPaused { get; set; }
    public int IntervalSeconds { get; set; } = 60;
    public int BufferSeconds { get; set; } = 30;
    public bool AutoClick { get; set; } = true;
    public bool AutoSendQueue { get; set; } = true;

    public bool TrayHintShown { get; set; }
    public NotificationOptions Notifications { get; set; } = new();
    public HotkeyOptions Hotkeys { get; set; } = new();
}
