using Forms = System.Windows.Forms;
using Drawing = System.Drawing;
using System.IO;

namespace ClaudeAutoContinue.Services;

internal enum NotifyKind { LimitReset, MessageSent, ResponseFinished, Error }

/// <summary>Ícone da área de notificações + notificações do Windows (balões/toasts do NotifyIcon).</summary>
internal sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ContextMenuStrip _menu = new();
    private readonly Forms.ToolStripMenuItem _pause = new();
    private readonly Forms.ToolStripMenuItem _resume = new();
    private readonly Forms.ToolStripMenuItem _open = new();
    private readonly Forms.ToolStripMenuItem _status = new();
    private readonly Forms.ToolStripMenuItem _exit = new();
    private bool _running;
    private bool _isPaused;
    private readonly Func<NotificationOptions> _options;

    public event Action? OpenRequested;
    public event Action? PauseRequested;
    public event Action? ResumeRequested;
    public event Action? StatusRequested;
    public event Action? ExitRequested;

    public TrayService(Func<NotificationOptions> options)
    {
        _options = options;
        _icon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = AppInfo.Name,
            Visible = true,
            ContextMenuStrip = _menu
        };

        var open = _open;
        var status = _status;
        var exit = _exit;
        open.Font = new Drawing.Font(open.Font, Drawing.FontStyle.Bold);
        open.Click += (_, _) => OpenRequested?.Invoke();
        _pause.Click += (_, _) => PauseRequested?.Invoke();
        _resume.Click += (_, _) => ResumeRequested?.Invoke();
        status.Click += (_, _) => StatusRequested?.Invoke();
        exit.Click += (_, _) => ExitRequested?.Invoke();

        _menu.Items.Add(open);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add(_pause);
        _menu.Items.Add(_resume);
        _menu.Items.Add(status);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add(exit);
        _menu.Renderer = new DarkRenderer();
        _menu.BackColor = Drawing.ColorTranslator.FromHtml("#303030");
        _menu.ForeColor = Drawing.ColorTranslator.FromHtml("#F0F0F0");
        foreach (Forms.ToolStripItem item in _menu.Items) item.ForeColor = _menu.ForeColor;

        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) OpenRequested?.Invoke(); };
        ApplyLanguage();
        SetMonitoringState(running: false, paused: false);
    }

    /// <summary>Atualiza os textos do menu da bandeja para o idioma atual.</summary>
    public void ApplyLanguage()
    {
        _open.Text = Loc.T("y.open");
        _pause.Text = Loc.T("b.pause");
        _resume.Text = Loc.T("b.resume");
        _status.Text = Loc.T("y.status");
        _exit.Text = Loc.T("menu.exit");
        SetMonitoringState(_running, _isPaused);
    }

    public void SetMonitoringState(bool running, bool paused)
    {
        // Pausar só faz sentido com a monitorização ativa e não pausada; retomar o inverso.
        _running = running; _isPaused = paused;
        _pause.Enabled = running && !paused;
        _resume.Enabled = running && paused;
        var text = AppInfo.Name + " — " + Loc.T(running ? (paused ? "y.tpaused" : "y.tmon") : "y.tstop");
        _icon.Text = text.Length > 63 ? text[..63] : text; // limite do NotifyIcon.Text
    }

    public void Notify(NotifyKind kind, string title, string text)
    {
        var o = _options();
        var enabled = kind switch
        {
            NotifyKind.LimitReset => o.LimitReset,
            NotifyKind.MessageSent => o.MessageSent,
            NotifyKind.ResponseFinished => o.ResponseFinished,
            NotifyKind.Error => o.Error,
            _ => true
        };
        if (enabled) Show(title, text, kind == NotifyKind.Error ? Forms.ToolTipIcon.Error : Forms.ToolTipIcon.Info);
    }

    /// <summary>Balão incondicional (dicas da própria app, estado pedido pelo utilizador).</summary>
    public void Show(string title, string text, Forms.ToolTipIcon icon = Forms.ToolTipIcon.Info)
    {
        try { _icon.ShowBalloonTip(6000, title, string.IsNullOrWhiteSpace(text) ? " " : text, icon); }
        catch { }
    }

    private static Drawing.Icon LoadIcon()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "windows", "claude-ac.ico");
            if (File.Exists(path)) return new Drawing.Icon(path);
        }
        catch { }
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                var icon = Drawing.Icon.ExtractAssociatedIcon(exe);
                if (icon is not null) return icon;
            }
        }
        catch { }
        return Drawing.SystemIcons.Application;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
    }

    private sealed class DarkRenderer : Forms.ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { }
    }

    private sealed class DarkColors : Forms.ProfessionalColorTable
    {
        private static Drawing.Color C(string hex) => Drawing.ColorTranslator.FromHtml(hex);
        public override Drawing.Color ToolStripDropDownBackground => C("#303030");
        public override Drawing.Color MenuBorder => C("#666666");
        public override Drawing.Color MenuItemBorder => C("#1683D8");
        public override Drawing.Color MenuItemSelected => C("#414141");
        public override Drawing.Color ImageMarginGradientBegin => C("#303030");
        public override Drawing.Color ImageMarginGradientMiddle => C("#303030");
        public override Drawing.Color ImageMarginGradientEnd => C("#303030");
        public override Drawing.Color SeparatorDark => C("#666666");
        public override Drawing.Color SeparatorLight => C("#666666");
    }
}
