using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClaudeAutoContinue.Services;

namespace ClaudeAutoContinue;

public partial class MainWindow
{
    private void InitializeSettings()
    {
        _loadingSettings = true;
        try
        {
            _settings = JsonFile.LoadOrNew<AppSettings>(AppPaths.SettingsPath);
            _settings.Notifications ??= new NotificationOptions();
            _settings.Hotkeys ??= new HotkeyOptions();

            LanguageCombo.ItemsSource = SupportedLanguages;
            LanguageCombo.DisplayMemberPath = "Name";
            LanguageCombo.SelectedValuePath = "Code";
            if (!SupportedLanguages.Any(x => x.Code == _settings.Language)) _settings.Language = "en";
            LanguageCombo.SelectedValue = _settings.Language;

            // O estado real do Windows (registo) é a fonte de verdade para os dois arranques.
            _settings.LaunchAtStartup = StartupService.IsAppStartupEnabled();
            _settings.LaunchClaudeDesktopAtStartup = StartupService.IsClaudeStartupEnabled();
            StartupCheck.IsChecked = _settings.LaunchAtStartup;
            ClaudeStartupCheck.IsChecked = _settings.LaunchClaudeDesktopAtStartup;
            MinimizeClaudeCheck.IsChecked = _settings.MinimizeClaudeOnLaunch;
            UpdateStartupStatusTexts();

            SelectNumber(IntervalCombo, _settings.IntervalSeconds);
            SelectNumber(BufferCombo, _settings.BufferSeconds);
            AutoClickCheck.IsChecked = _settings.AutoClick;
            AutoSendQueueCheck.IsChecked = _settings.AutoSendQueue;

            NotifyLimitCheck.IsChecked = _settings.Notifications.LimitReset;
            NotifySentCheck.IsChecked = _settings.Notifications.MessageSent;
            NotifyFinishedCheck.IsChecked = _settings.Notifications.ResponseFinished;
            NotifyErrorCheck.IsChecked = _settings.Notifications.Error;
            LoadHotkeyBoxes(_settings.Hotkeys);

            ApplyLanguage(_settings.Language);
            if (_settings.Theme != "white" && _settings.Theme != "black") _settings.Theme = "black";
            ApplyTheme(_settings.Theme);
        }
        finally { _loadingSettings = false; }
        SaveSettings();
    }

    private void SaveSettings()
    {
        if (!JsonFile.Save(AppPaths.SettingsPath, _settings)) AddUiLog("x.setfail");
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings || LanguageCombo.SelectedValue is not string code) return;
        _settings.Language = code;
        ApplyLanguage(code);
        SaveSettings();
        SettingsFeedbackText.Text = Loc.T("f.langsaved");
    }

    // ------------------------------------------------------------------ Startup & Background

    private void UpdateStartupStatusTexts()
    {
        StartupStatusText.Text = Loc.T(StartupCheck.IsChecked == true ? "x.enabled" : "x.disabled");
        ClaudeStartupStatusText.Text = Loc.T(ClaudeStartupCheck.IsChecked == true ? "x.enabled" : "x.disabled");
    }

    private void StartupCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings || StartupCheck is null) return;
        var enable = StartupCheck.IsChecked == true;
        try
        {
            StartupService.SetAppStartup(enable);
            _settings.LaunchAtStartup = enable;
            SaveSettings();
            SettingsFeedbackText.Text = enable
                ? Loc.T("f.startOn")
                : Loc.T("f.startOff");
        }
        catch (Exception ex)
        {
            _loadingSettings = true;
            StartupCheck.IsChecked = StartupService.IsAppStartupEnabled();
            _loadingSettings = false;
            Msg(ex.Message, Loc.T("dlg.startup"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        UpdateStartupStatusTexts();
    }

    private async void ClaudeStartupCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings || ClaudeStartupCheck is null) return;
        var enable = ClaudeStartupCheck.IsChecked == true;
        try
        {
            if (enable)
            {
                ClaudeStartupCheck.IsEnabled = false;
                ClaudeStartupStatusText.Text = Loc.T("f.detect");
                var aumid = _settings.ClaudeAppUserModelId;
                if (string.IsNullOrWhiteSpace(aumid)) aumid = await StartupService.DiscoverClaudeAumidAsync();
                if (string.IsNullOrWhiteSpace(aumid))
                    throw new InvalidOperationException(Loc.T("f.noclaude"));
                _settings.ClaudeAppUserModelId = aumid;
                StartupService.SetClaudeStartup(true);
                _settings.LaunchClaudeDesktopAtStartup = true;
                SettingsFeedbackText.Text = Loc.T("f.claudeOn");
            }
            else
            {
                StartupService.SetClaudeStartup(false);
                _settings.LaunchClaudeDesktopAtStartup = false;
                SettingsFeedbackText.Text = Loc.T("f.claudeOff");
            }
            SaveSettings();
        }
        catch (Exception ex)
        {
            _loadingSettings = true;
            ClaudeStartupCheck.IsChecked = StartupService.IsClaudeStartupEnabled();
            _loadingSettings = false;
            Msg(ex.Message, Loc.T("dlg.startup"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            ClaudeStartupCheck.IsEnabled = true;
            UpdateStartupStatusTexts();
        }
    }

    private void MinimizeClaudeCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings || MinimizeClaudeCheck is null) return;
        _settings.MinimizeClaudeOnLaunch = MinimizeClaudeCheck.IsChecked == true;
        SaveSettings();
    }

    private async Task EnsureClaudeDesktopAsync()
    {
        var (ok, message) = await StartupService.EnsureClaudeRunningAsync(_settings.ClaudeAppUserModelId, _settings.MinimizeClaudeOnLaunch);
        AddUiLogRaw("Claude Desktop: " + message);
        if (!ok) ReportError("Claude Desktop: " + message);
    }

    // ------------------------------------------------------------------ notificações

    private void NotifyOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings || NotifyLimitCheck is null || NotifyErrorCheck is null) return;
        _settings.Notifications.LimitReset = NotifyLimitCheck.IsChecked == true;
        _settings.Notifications.MessageSent = NotifySentCheck.IsChecked == true;
        _settings.Notifications.ResponseFinished = NotifyFinishedCheck.IsChecked == true;
        _settings.Notifications.Error = NotifyErrorCheck.IsChecked == true;
        SaveSettings();
    }

    // ------------------------------------------------------------------ atalhos globais

    private TextBox[] HotkeyBoxes => new[] { HkPauseBox, HkResumeBox, HkWindowBox, HkAutoSendBox, HkStopBox };

    private void LoadHotkeyBoxes(HotkeyOptions h)
    {
        HkPauseBox.Text = h.Pause;
        HkResumeBox.Text = h.Resume;
        HkWindowBox.Text = h.ToggleWindow;
        HkAutoSendBox.Text = h.ToggleAutoSend;
        HkStopBox.Text = h.StopAll;
    }

    private HotkeyOptions ReadHotkeyBoxes() => new()
    {
        Pause = HkPauseBox.Text,
        Resume = HkResumeBox.Text,
        ToggleWindow = HkWindowBox.Text,
        ToggleAutoSend = HkAutoSendBox.Text,
        StopAll = HkStopBox.Text
    };

    private Dictionary<string, string> ApplyHotkeys(bool showFeedback)
    {
        var h = _settings.Hotkeys;
        var items = new List<(string, string, Action)>
        {
            ("Pause", h.Pause, () => Dispatcher.InvokeAsync(() => { if (IsMonitoring) SetPaused(true); })),
            ("Resume", h.Resume, () => Dispatcher.InvokeAsync(() => { if (IsMonitoring) SetPaused(false); })),
            ("ToggleWindow", h.ToggleWindow, () => Dispatcher.InvokeAsync(ToggleWindow)),
            ("ToggleAutoSend", h.ToggleAutoSend, () => Dispatcher.InvokeAsync(ToggleAutoSendFromHotkey)),
            ("StopAll", h.StopAll, () => Dispatcher.InvokeAsync(StopAllActions)),
        };
        var result = _hotkeys!.ApplyAll(items);
        var failed = result.Where(kv => kv.Value.Length > 0).ToList();
        if (showFeedback)
            HotkeyFeedbackText.Text = failed.Count == 0 ? Loc.T("f.hkok") : string.Join("\n", failed.Select(kv => $"{HotkeyLabel(kv.Key)}: {kv.Value}"));
        else if (failed.Count > 0)
        {
            var text = Loc.T("f.hkfailed", string.Join("; ", failed.Select(kv => $"{HotkeyLabel(kv.Key)} ({kv.Value})")));
            AddUiLogRaw(text);
            HotkeyFeedbackText.Text = text;
        }
        return result;
    }

    private static string HotkeyLabel(string name) => name switch
    {
        "Pause" => Loc.T("b.pause"),
        "Resume" => Loc.T("b.resume"),
        "ToggleWindow" => Loc.T("hk.window"),
        "ToggleAutoSend" => Loc.T("hk.auto"),
        "StopAll" => Loc.T("b.stopall"),
        _ => name
    };

    private void ToggleAutoSendFromHotkey()
    {
        var on = AutoSendQueueCheck.IsChecked != true;
        AutoSendQueueCheck.IsChecked = on; // dispara ControlOption_Changed: guarda e informa o motor
        _tray?.Show(AppInfo.Name, Loc.T(on ? "y.on" : "y.off"));
    }

    private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.ImeProcessed) key = e.ImeProcessedKey;
        if (key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None) return; // navegação normal
        e.Handled = true;
        if (HotkeyParser.IsModifierKey(key)) return;
        var text = HotkeyParser.Format(HotkeyParser.ModsFrom(Keyboard.Modifiers), key);
        ((TextBox)sender).Text = text;
        HotkeyFeedbackText.Text = HotkeyParser.TryParse(text, out _, out _, out var error)
            ? Loc.T("f.hkpress")
            : error;
    }

    private void HotkeysApply_Click(object sender, RoutedEventArgs e)
    {
        var previous = _settings.Hotkeys;
        _settings.Hotkeys = ReadHotkeyBoxes();
        var result = ApplyHotkeys(showFeedback: true);
        if (result.Values.Any(v => v.Length > 0))
        {
            // Mantém os atalhos anteriores em vigor se algum novo falhar.
            var message = HotkeyFeedbackText.Text;
            _settings.Hotkeys = previous;
            ApplyHotkeys(showFeedback: false);
            LoadHotkeyBoxes(previous);
            HotkeyFeedbackText.Text = message + "\n" + Loc.T("f.hkkept");
            return;
        }
        SaveSettings();
    }

    private void HotkeysDefaults_Click(object sender, RoutedEventArgs e)
    {
        LoadHotkeyBoxes(new HotkeyOptions());
        HotkeyFeedbackText.Text = Loc.T("f.hkdef");
    }
}
