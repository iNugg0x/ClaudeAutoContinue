using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using ClaudeAutoContinue.Services;

namespace ClaudeAutoContinue;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _uiTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private Process? _watcher;
    private readonly string _logPath = AppPaths.WatcherLogPath;
    private long _logPosition;
    private DateTime? _resetAt;
    private int _checks;
    private int _clicks;
    private bool _exiting;
    private bool _cleanedUp;
    private bool _ready;
    private bool _paused;

    private readonly ObservableCollection<QueueEntry> _queue = new();
    private readonly List<string> _draftFiles = new();
    private DateTime _lastQueueRead = DateTime.MinValue;

    private readonly QueueStore _queueStore = new();
    private readonly HistoryStore _history = new();
    private readonly SentLedger _ledger = new();
    private TrayService? _tray;
    private HotkeyService? _hotkeys;
    private AppSettings _settings = new();
    private bool _loadingSettings;

    // Transições observadas nas linhas VERIFICACAO do motor (para as notificações).
    private bool? _lastLimited;
    private bool? _lastResponding;
    private DateTime _lastErrorNotice = DateTime.MinValue;
    private string _lastErrorText = "";

    public bool IsMonitoring => _watcher is { HasExited: false };

    // ------------------------------------------------------------------ textos dinâmicos (re-traduzidos ao mudar de idioma)
    private Func<string> _mainText = () => Loc.T("m.ready");
    private Func<string> _subText = () => Loc.T("s.ready");
    private string _statusKey = "st.stopped";
    private bool _statusActive;
    private string _versionText = "2.0.0";

    private void SetMain(string key, params object[] args)
    {
        _mainText = () => Loc.T(key, args);
        MainStateText.Text = _mainText();
    }

    private void SetSub(string key, params object[] args)
    {
        _subText = () => Loc.T(key, args);
        SubStateText.Text = _subText();
    }

    private void SetSubFactory(Func<string> factory)
    {
        _subText = factory;
        SubStateText.Text = factory();
    }

    /// <summary>Uma linha da lista «Recent activity»: guarda a chave/texto original para poder ser re-traduzida.</summary>
    private sealed class LogItem
    {
        public string? Time;
        public string? Key;
        public object[] Args = Array.Empty<object>();
        public string? Raw;       // texto bruto sem tradução
        public string? Engine;    // linha do motor (PowerShell) a traduzir
        public override string ToString()
        {
            var text = Engine is not null ? Loc.Data(Engine) : Raw ?? Loc.T(Key ?? "", Args);
            return Time is null ? text : $"{Time}  {text}";
        }
    }

    public MainWindow(bool startMinimized)
    {
        InitializeComponent();
        AppPaths.EnsureDirs();

        InitializeSettings();
        QueueList.ItemsSource = _queue;
        HistoryList.ItemsSource = _historyView;
        TemplateList.ItemsSource = _templates;

        _tray = new TrayService(() => _settings.Notifications);
        _tray.OpenRequested += () => Dispatcher.InvokeAsync(ShowFromTray);
        _tray.PauseRequested += () => Dispatcher.InvokeAsync(() => SetPaused(true));
        _tray.ResumeRequested += () => Dispatcher.InvokeAsync(() => SetPaused(false));
        _tray.StatusRequested += () => Dispatcher.InvokeAsync(ShowClaudeStatusBalloon);
        _tray.ExitRequested += () => Dispatcher.InvokeAsync(ExitApplication);

        _hotkeys = new HotkeyService();
        ApplyHotkeys(showFeedback: false);

        StartupService.RefreshEntries();
        LoadQueue();
        LoadTemplates();
        ReloadHistory();
        RefreshStats();

        _versionText = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "2.0.0";
        AboutVersionText.Text = Loc.T("a.ver", _versionText);
        AboutDataPathText.Text = AppPaths.DataDir;
        AboutLogPathText.Text = AppPaths.WatcherLogPath;

        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized && !_exiting) HideToTray(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) Dispatcher.InvokeAsync(PromptUncertainMessages); };

        MainTabs.SelectionChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.OriginalSource, MainTabs)) return; // ignora SelectionChanged de ComboBox/ListView internos
            if (MainTabs.SelectedIndex == 3) RefreshStats();
            if (MainTabs.SelectedIndex == 2) ReloadHistory();
        };
        _uiTimer.Tick += (_, _) => UiTick();
        _uiTimer.Start();
        SetStatus(false, "st.stopped");
        AddUiLog("m.ready");
        _ready = true;

        // Arranque com o Windows: retomar a monitorização se estava ativa antes do encerramento.
        if (_settings.MonitoringWasActive) StartMonitoring(automatic: true);
        if (startMinimized && _settings.LaunchClaudeDesktopAtStartup) _ = EnsureClaudeDesktopAsync();
        if (startMinimized && _queue.Any(q => q.Status == QueueStatus.Uncertain))
            _tray.Notify(NotifyKind.Error, Loc.T("n.err.t"), Loc.T("n.unc.x"));
    }

    private void UiTick()
    {
        ReadNewLogLines();
        UpdateCountdown();
        CheckWatcherState();
        RefreshQueueFromDisk();
        RefreshHistoryIfChanged();
    }

    // ------------------------------------------------------------------ monitorização

    private void StartStopButton_Click(object sender, RoutedEventArgs e)
    {
        if (IsMonitoring) { StopWatcher(userRequested: true); return; }
        StartMonitoring(automatic: false);
    }

    private void StartMonitoring(bool automatic)
    {
        if (IsMonitoring) return;
        try
        {
            var script = Path.Combine(AppContext.BaseDirectory, "windows", "resume-watcher.ps1");
            if (!File.Exists(script))
            {
                var msg = Loc.T("x.noengine", script);
                if (automatic) { _tray?.Notify(NotifyKind.Error, AppInfo.Name, msg); AddUiLogRaw(msg); }
                else Msg(msg, "ClaudeAutoContinue", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(_logPath)!);
            _logPosition = File.Exists(_logPath) ? new FileInfo(_logPath).Length : 0;
            _checks = 0; _clicks = 0;
            ChecksValue.Text = "0"; ClicksValue.Text = "0";
            _resetAt = null;
            CountdownText.Text = "--:--:--";
            ResetTimeText.Text = Loc.T("r.none");
            _lastLimited = null; _lastResponding = null;

            if (!automatic) _paused = false; else _paused = _settings.MonitoringPaused;
            WriteControlFile();

            var interval = SelectedNumber(IntervalCombo, 60);
            var buffer = SelectedNumber(BufferCombo, 30);

            var start = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = AppContext.BaseDirectory
            };
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-ExecutionPolicy");
            start.ArgumentList.Add("Bypass");
            start.ArgumentList.Add("-File");
            start.ArgumentList.Add(script);
            start.ArgumentList.Add("-IntervalSeconds");
            start.ArgumentList.Add(interval.ToString());
            start.ArgumentList.Add("-BufferSeconds");
            start.ArgumentList.Add(buffer.ToString());
            if (AutoClickCheck.IsChecked != true) start.ArgumentList.Add("-NoClick");
            start.ArgumentList.Add("-NoToast"); // as notificações passam a ser geridas pela aplicação
            start.ArgumentList.Add("-QueuePath");
            start.ArgumentList.Add(AppPaths.QueuePath);
            start.ArgumentList.Add("-ControlPath");
            start.ArgumentList.Add(AppPaths.ControlPath);
            if (AutoSendQueueCheck.IsChecked == true) start.ArgumentList.Add("-AutoSendQueue");

            _watcher = Process.Start(start) ?? throw new InvalidOperationException("Could not start the PowerShell process.");

            _settings.MonitoringWasActive = true;
            _settings.MonitoringPaused = _paused;
            SaveSettings();

            SetRunningUi(true);
            SetStatus(true, _paused ? "st.paused" : "st.starting");
            SetMain(_paused ? "m.paused" : "m.starting");
            SetSub("s.every", interval, buffer);
            AddUiLog(automatic ? "x.resauto" : "x.started");
        }
        catch (Exception ex)
        {
            SetRunningUi(false);
            SetStatus(false, "st.error");
            AddUiLogRaw(Loc.T("dlg.start") + ": " + ex.Message);
            ReportError(Loc.T("x.nostart", ex.Message));
            if (!automatic) Msg(ex.Message, Loc.T("dlg.start"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static int SelectedNumber(ComboBox combo, int fallback)
    {
        if (combo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var value)) return value;
        return fallback;
    }

    private static void SelectNumber(ComboBox combo, int value)
    {
        foreach (var o in combo.Items)
            if (o is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var v) && v == value) { combo.SelectedItem = item; return; }
    }

    /// <param name="userRequested">true = o utilizador parou; false = encerramento da app (mantém "estava ativa").</param>
    private void StopWatcher(bool userRequested)
    {
        try
        {
            if (_watcher is { HasExited: false })
            {
                _watcher.Kill(entireProcessTree: true);
                _watcher.WaitForExit(1500);
            }
        }
        catch (Exception ex) { AddUiLogRaw(ex.Message); }
        _watcher?.Dispose();
        _watcher = null;

        if (userRequested)
        {
            _settings.MonitoringWasActive = false;
            _settings.MonitoringPaused = false;
            _paused = false;
            SaveSettings();
            SetRunningUi(false);
            SetStatus(false, "st.stopped");
            SetMain("m.stopped");
            SetSub("s.stopped");
            AddUiLog("m.stopped");
            RecoverInterruptedSends();
        }
    }

    private void PauseResumeButton_Click(object sender, RoutedEventArgs e) => SetPaused(!_paused);

    private void SetPaused(bool paused)
    {
        if (!IsMonitoring) return;
        _paused = paused;
        _settings.MonitoringPaused = paused;
        SaveSettings();
        WriteControlFile();
        SetRunningUi(true);
        SetStatus(true, paused ? "st.paused" : "st.monitoring");
        SetMain(paused ? "m.paused" : "m.resumed");
        SetSub(paused ? "s.paused" : "s.resumed");
        AddUiLog(paused ? "m.paused" : "m.resumed");
    }

    /// <summary>Pára já a monitorização e qualquer envio em curso.</summary>
    private void StopAllActions()
    {
        AddUiLog("x.stopalllog");
        _settings.MonitoringWasActive = false;
        StopWatcher(userRequested: true);
        KillQueueSenders();
        Thread.Sleep(300);
        RecoverInterruptedSends();
        _tray?.Show(AppInfo.Name, Loc.T("y.allstopped"));
    }

    private void StopAllButton_Click(object sender, RoutedEventArgs e) => StopAllActions();

    private static void KillQueueSenders()
    {
        try
        {
            var psi = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add("Get-CimInstance Win32_Process -Filter \"Name='powershell.exe'\" | Where-Object { $_.CommandLine -like '*queue-sender.ps1*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }");
            using var p = Process.Start(psi);
            p?.WaitForExit(8000);
        }
        catch { }
    }

    /// <summary>Estado partilhado com o motor: o motor lê-o em cada ciclo (pausa, envio automático, cliques).</summary>
    private void WriteControlFile()
    {
        JsonFile.Save(AppPaths.ControlPath, new
        {
            paused = _paused,
            autoSend = AutoSendQueueCheck.IsChecked == true,
            autoClick = AutoClickCheck.IsChecked == true
        });
    }

    private void ControlOption_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready || _loadingSettings) return;
        _settings.AutoClick = AutoClickCheck.IsChecked == true;
        _settings.AutoSendQueue = AutoSendQueueCheck.IsChecked == true;
        SaveSettings();
        WriteControlFile();
    }

    private void SetRunningUi(bool running)
    {
        StartStopButton.Content = Loc.T(running ? "b.stop" : "b.start");
        PauseButton.IsEnabled = running;
        PauseButton.Content = Loc.T(_paused ? "b.resume" : "b.pause");
        IntervalCombo.IsEnabled = !running;
        BufferCombo.IsEnabled = !running;
        // Cliques e envio automático são lidos dinamicamente pelo motor: podem mudar com a monitorização ativa.
        _tray?.SetMonitoringState(running, _paused);
    }

    private void ReadNewLogLines()
    {
        if (!File.Exists(_logPath)) return;
        try
        {
            using var stream = new FileStream(_logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length < _logPosition) _logPosition = 0;
            stream.Seek(_logPosition, SeekOrigin.Begin);
            using var reader = new StreamReader(stream);
            string? line;
            while ((line = reader.ReadLine()) is not null) ProcessLogLine(line);
            _logPosition = stream.Position;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void ProcessLogLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        var match = Regex.Match(line, @"^\[(?<time>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})\]\s*(?<message>.*)$");
        var message = match.Success ? match.Groups["message"].Value : line;
        var time = match.Success ? match.Groups["time"].Value[11..] : DateTime.Now.ToString("HH:mm:ss");
        AddEngineLog(time, message);

        HandleNotifications(message);

        var check = Regex.Match(message, @"VERIFICACAO #(?<n>\d+)");
        if (check.Success && int.TryParse(check.Groups["n"].Value, out var n))
        {
            _checks = n;
            ChecksValue.Text = _checks.ToString();
        }

        if (message.Contains("CLIQUE ENVIADO", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("CLIQUE EXECUTADO", StringComparison.OrdinalIgnoreCase))
        {
            _clicks++;
            ClicksValue.Text = _clicks.ToString();
            SetMain("m.click");
            SetSub("s.click");
            SetStatus(true, "st.trig");
            _history.Append(new HistoryEntry { Event = "Click", Origin = "Auto", Result = "Click sent", Detail = message });
        }
        else if (message.Contains("LIMITE DETETADO", StringComparison.OrdinalIgnoreCase))
        {
            SetMain("m.limit");
            SetSub("s.limitwait");
            SetStatus(true, "st.limitdet");
            _history.Append(new HistoryEntry { Event = "Limit", Origin = "Auto", Result = "Limit detected", Detail = message });
        }
        else if (message.Contains("PAUSADO", StringComparison.OrdinalIgnoreCase) && message.StartsWith("MONITORIZACAO", StringComparison.OrdinalIgnoreCase))
        {
            SetStatus(true, "st.paused");
        }
        else if (message.Contains("FILA: Claude está livre", StringComparison.OrdinalIgnoreCase))
        {
            SetMain("m.sending");
            SetSub("s.free");
            SetStatus(true, "st.sending");
        }
        else if (message.Contains("CICLO: limite de tokens voltou", StringComparison.OrdinalIgnoreCase))
        {
            SetMain("m.newlimit");
            SetSub("s.newlimit");
            SetStatus(true, "st.active");
        }
        else if (message.Contains("FILA: verificada", StringComparison.OrdinalIgnoreCase))
        {
            SetSub("s.qchecked");
        }
        else if (message.Contains("Claude=ABERTO", StringComparison.OrdinalIgnoreCase))
        {
            var responding = message.Contains("A responder=SIM", StringComparison.OrdinalIgnoreCase);
            var limited = message.Contains("Limite=ATIVO", StringComparison.OrdinalIgnoreCase);
            var queuePending = message.Contains("Fila=MENSAGENS PENDENTES", StringComparison.OrdinalIgnoreCase);

            if (limited)
            {
                SetMain("m.limit");
                SetSub(responding ? "s.limresp" : "s.limnoresp");
                SetStatus(true, "st.limit");
            }
            else
            {
                SetMain(responding ? "m.resp" : "m.avail");
                SetSubFactory(() => Loc.T(responding ? "s.inprog" : "s.noinprog")
                    + " • " + Loc.T(queuePending ? "s.qmsgs" : "s.qchk")
                    + " • " + Loc.T("s.nolim"));
                SetStatus(true, responding ? "st.resp" : "st.avail");
            }
        }
        else if (message.Contains("Claude=NAO DETETADO", StringComparison.OrdinalIgnoreCase))
        {
            SetMain("m.look");
            SetSub("s.nofound");
            SetStatus(true, "st.look");
        }
        else if (message.Contains("Reset previsto:", StringComparison.OrdinalIgnoreCase))
        {
            var timeMatch = Regex.Match(message, @"(?<h>\d{1,2}):(?<m>\d{2})");
            if (timeMatch.Success) SetResetTime(timeMatch.Groups["h"].Value, timeMatch.Groups["m"].Value);
        }

        var resetMatch = Regex.Match(message, @"Reset=(?<h>\d{2}):(?<m>\d{2}):(?<s>\d{2})");
        if (resetMatch.Success) SetResetTime(resetMatch.Groups["h"].Value, resetMatch.Groups["m"].Value);
    }

    /// <summary>Notificações do Windows derivadas do que o motor regista.</summary>
    private void HandleNotifications(string message)
    {
        if (_tray is null) return;

        var verify = Regex.Match(message, @"Claude=(?<app>ABERTO|NAO DETETADO) \| A responder=(?<resp>SIM|NAO) \| Limite=(?<lim>ATIVO|SEM LIMITE VISIVEL)");
        if (verify.Success && verify.Groups["app"].Value == "ABERTO")
        {
            var limited = verify.Groups["lim"].Value == "ATIVO";
            var responding = verify.Groups["resp"].Value == "SIM";
            if (_lastLimited == true && !limited)
                _tray.Notify(NotifyKind.LimitReset, Loc.T("n.reset.t"), Loc.T("n.reset.x"));
            if (_lastResponding == true && !responding)
                _tray.Notify(NotifyKind.ResponseFinished, Loc.T("n.fin.t"), Loc.T("n.fin.x"));
            _lastLimited = limited;
            _lastResponding = responding;
        }

        var sent = Regex.Match(message, @"FILA: Mensagem (?<id>[0-9a-fA-F]+) enviada");
        if (sent.Success)
        {
            var q = _queue.FirstOrDefault(x => x.Id == sent.Groups["id"].Value);
            _tray.Notify(NotifyKind.MessageSent, Loc.T("n.sent.t"), q?.Preview ?? Loc.T("n.sent.x"));
        }

        if (message.StartsWith("FILA: Falha", StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("ERRO", StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("FILA: ERRO", StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("FALHA", StringComparison.OrdinalIgnoreCase))
            ReportError(message);
    }

    /// <summary>Notifica erros sem inundar: o mesmo texto só volta a notificar após 5 minutos.</summary>
    private void ReportError(string text)
    {
        var now = DateTime.Now;
        if (text == _lastErrorText && (now - _lastErrorNotice).TotalMinutes < 5) return;
        _lastErrorText = text;
        _lastErrorNotice = now;
        _history.Append(new HistoryEntry { Event = "Error", Origin = "Auto", Result = "Error", Detail = text });
        var shown = Loc.Data(text);
        _tray?.Notify(NotifyKind.Error, Loc.T("n.err.t"), shown.Length > 200 ? shown[..200] + "…" : shown);
    }

    private void SetResetTime(string hour, string minute)
    {
        if (!int.TryParse(hour, out var h) || !int.TryParse(minute, out var m)) return;
        var candidate = DateTime.Today.AddHours(h).AddMinutes(m);
        if (candidate < DateTime.Now.AddMinutes(-2)) candidate = candidate.AddDays(1);
        _resetAt = candidate;
        ResetTimeText.Text = candidate.ToString("dd/MM/yyyy HH:mm");
        UpdateCountdown();
    }

    private void UpdateCountdown()
    {
        if (_resetAt is not DateTime reset) { CountdownText.Text = "--:--:--"; return; }
        var remaining = reset - DateTime.Now;
        if (remaining <= TimeSpan.Zero)
        {
            CountdownText.Text = "00:00:00";
            if (IsMonitoring && !_paused)
            {
                SetMain("m.resetreached");
                SetSub("s.resetwait");
            }
            return;
        }
        CountdownText.Text = $"{(int)remaining.TotalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}";
    }

    private void CheckWatcherState()
    {
        if (_watcher is null || !_watcher.HasExited) return;
        var code = _watcher.ExitCode;
        _watcher.Dispose();
        _watcher = null;
        SetRunningUi(false);
        SetStatus(false, "st.stopped");
        SetMain("m.ended");
        SetSub("s.exited", code);
        AddUiLog("s.exited", code);
        ReportError(Loc.T("x.engstopped", code));
    }

    private void SetStatus(bool active, string key)
    {
        _statusKey = key;
        _statusActive = active;
        StatusLabel.Text = Loc.T(key);
        StatusDot.Fill = active
            ? new SolidColorBrush(Color.FromRgb(67, 199, 139))
            : new SolidColorBrush(Color.FromRgb(146, 151, 161));
    }

    private void AddLogItem(LogItem item)
    {
        LogList.Items.Insert(0, item);
        while (LogList.Items.Count > 100) LogList.Items.RemoveAt(LogList.Items.Count - 1);
    }

    /// <summary>Linha própria da app, identificada por uma chave de tradução.</summary>
    private void AddUiLog(string key, params object[] args) => AddLogItem(new LogItem { Key = key, Args = args });

    /// <summary>Texto que não precisa de tradução (por exemplo uma mensagem do sistema).</summary>
    private void AddUiLogRaw(string text) => AddLogItem(new LogItem { Raw = text });

    /// <summary>Linha do motor (PowerShell): mostrada no idioma atual.</summary>
    private void AddEngineLog(string time, string message) => AddLogItem(new LogItem { Time = time, Engine = message });

    private void RefreshLogLanguage()
    {
        var items = LogList.Items.Cast<object>().ToList();
        LogList.Items.Clear();
        foreach (var i in items) LogList.Items.Add(i);
    }

    private MessageBoxResult Msg(string text, string title, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.Information)
    {
        return IsVisible
            ? MessageBox.Show(this, text, title, buttons, image)
            : MessageBox.Show(text, title, buttons, image);
    }

    // ------------------------------------------------------------------ bandeja / ciclo de vida

    public void ShowFromTray()
    {
        if (_exiting) return;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true; Topmost = false; // traz para a frente mesmo vindo de segundo plano
        Focus();
    }

    private void HideToTray()
    {
        Hide();
        if (!_settings.TrayHintShown)
        {
            _settings.TrayHintShown = true;
            SaveSettings();
            _tray?.Show(AppInfo.Name, Loc.T("y.hint"));
        }
    }

    private void ToggleWindow()
    {
        if (IsVisible && WindowState != WindowState.Minimized) HideToTray(); else ShowFromTray();
    }

    private void ShowClaudeStatusBalloon()
    {
        var text = $"{MainStateText.Text}\n{SubStateText.Text}";
        _tray?.Show(Loc.T("y.statust"), text.Length > 250 ? text[..250] + "…" : text);
    }

    private void MenuHide_Click(object sender, RoutedEventArgs e) => HideToTray();
    private void MenuExit_Click(object sender, RoutedEventArgs e) => ExitApplication();

    private void MenuAbout_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 6;

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // Fechar a janela minimiza para a bandeja: o processo continua a monitorizar.
        if (_exiting) return;
        e.Cancel = true;
        HideToTray();
    }

    public void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;
        Cleanup();
        Application.Current.Shutdown();
    }

    /// <summary>Fim de sessão do Windows (logoff/encerramento): guarda tudo; o estado "monitorização ativa" mantém-se.</summary>
    public void PrepareForSessionEnd()
    {
        _exiting = true;
        Cleanup();
    }

    private void Cleanup()
    {
        if (_cleanedUp) return;
        _cleanedUp = true;
        try { _uiTimer.Stop(); } catch { }
        try { SaveQueue(); } catch { }
        try { SaveSettings(); } catch { }
        // userRequested:false → mantém MonitoringWasActive para retomar no próximo arranque.
        try { StopWatcher(userRequested: false); } catch { }
        try { _hotkeys?.Dispose(); } catch { }
        try { _tray?.Dispose(); } catch { }
    }

    // ------------------------------------------------------------------ temas (Delquen)

    private static readonly Dictionary<string, string[]> ThemePalettes = new()
    {
        // Control, ControlText, ControlLight, ControlLightLight, ControlDark, ControlDarkDark, Window, WindowText, GrayText, Highlight, HighlightText
        ["black"] = new[] { "#303030", "#F0F0F0", "#414141", "#4D4D4D", "#252525", "#1A1A1A", "#414141", "#F0F0F0", "#B8B8B8", "#1683D8", "#FFFFFF" },
        ["white"] = new[] { "#F0F0F0", "#000000", "#E3E3E3", "#FFFFFF", "#A0A0A0", "#696969", "#FFFFFF", "#000000", "#6D6D6D", "#1683D8", "#FFFFFF" },
    };

    // AppBg, PanelBg, BtnBg, BtnHover, Border, Accent, AccentHover, Text, Muted, InputBg, InputText
    private static readonly Dictionary<string, string[]> BrandPalettes = new()
    {
        ["black"] = new[] { "#252525", "#303030", "#414141", "#4D4D4D", "#666666", "#1683D8", "#2E94E3", "#F0F0F0", "#B8B8B8", "#1E1E1E", "#F0F0F0" },
        ["white"] = new[] { "#E9E9E9", "#F7F7F7", "#E1E1E1", "#D2D2D2", "#C8C8C8", "#1683D8", "#2E94E3", "#1A1A1A", "#6D6D6D", "#FFFFFF", "#000000" },
    };
    private static readonly string[] BrandKeys = { "AppBgBrush", "PanelBgBrush", "BtnBgBrush", "BtnHoverBrush", "BorderBrushX", "AccentBrush", "AccentHoverBrush", "TextBrush", "MutedBrush", "InputBgBrush", "InputTextBrush" };

    private static void SetSystemColor(ResourceDictionary res, ResourceKey brushKey, ResourceKey colorKey, string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        res[brushKey] = brush;
        res[colorKey] = color;
    }

    private void ApplyTheme(string theme)
    {
        if (!ThemePalettes.TryGetValue(theme, out var p)) { theme = "black"; p = ThemePalettes[theme]; }
        var r = Application.Current.Resources;
        SetSystemColor(r, SystemColors.ControlBrushKey, SystemColors.ControlColorKey, p[0]);
        SetSystemColor(r, SystemColors.ControlTextBrushKey, SystemColors.ControlTextColorKey, p[1]);
        SetSystemColor(r, SystemColors.ControlLightBrushKey, SystemColors.ControlLightColorKey, p[2]);
        SetSystemColor(r, SystemColors.ControlLightLightBrushKey, SystemColors.ControlLightLightColorKey, p[3]);
        SetSystemColor(r, SystemColors.ControlDarkBrushKey, SystemColors.ControlDarkColorKey, p[4]);
        SetSystemColor(r, SystemColors.ControlDarkDarkBrushKey, SystemColors.ControlDarkDarkColorKey, p[5]);
        SetSystemColor(r, SystemColors.WindowBrushKey, SystemColors.WindowColorKey, p[6]);
        SetSystemColor(r, SystemColors.WindowTextBrushKey, SystemColors.WindowTextColorKey, p[7]);
        SetSystemColor(r, SystemColors.GrayTextBrushKey, SystemColors.GrayTextColorKey, p[8]);
        SetSystemColor(r, SystemColors.HighlightBrushKey, SystemColors.HighlightColorKey, p[9]);
        SetSystemColor(r, SystemColors.HighlightTextBrushKey, SystemColors.HighlightTextColorKey, p[10]);
        SetSystemColor(r, SystemColors.MenuBrushKey, SystemColors.MenuColorKey, p[0]);
        SetSystemColor(r, SystemColors.MenuTextBrushKey, SystemColors.MenuTextColorKey, p[1]);
        SetSystemColor(r, SystemColors.MenuBarBrushKey, SystemColors.MenuBarColorKey, p[0]);
        SetSystemColor(r, SystemColors.ScrollBarBrushKey, SystemColors.ScrollBarColorKey, p[0]);
        SetSystemColor(r, SystemColors.WindowFrameBrushKey, SystemColors.WindowFrameColorKey, theme == "black" ? "#666666" : "#646464");
        r[SystemColors.InactiveSelectionHighlightBrushKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(p[9]));
        r[SystemColors.InactiveSelectionHighlightTextBrushKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(p[10]));
        var bp = BrandPalettes[theme];
        for (int i = 0; i < BrandKeys.Length; i++)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bp[i]));
            b.Freeze();
            r[BrandKeys[i]] = b;
        }
        ThemeCurrentText.Text = Loc.T("t.current", Loc.T(theme == "white" ? "th.white" : "th.black"));
    }

    private void ThemesButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = ThemesButton, Placement = PlacementMode.Bottom };
        var white = new MenuItem { Header = Loc.T("th.white"), IsChecked = _settings.Theme == "white" };
        var black = new MenuItem { Header = Loc.T("th.black"), IsChecked = _settings.Theme == "black" };
        white.Click += (_, _) => ChooseTheme("white");
        black.Click += (_, _) => ChooseTheme("black");
        menu.Items.Add(white);
        menu.Items.Add(black);
        menu.IsOpen = true;
    }

    private void ChooseTheme(string theme)
    {
        _settings.Theme = theme;
        ApplyTheme(theme);
        SaveSettings();
        SettingsFeedbackText.Text = Loc.T("f.theme", Loc.T(theme == "white" ? "th.white" : "th.black"));
    }
}
