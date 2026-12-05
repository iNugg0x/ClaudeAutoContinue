using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ClaudeAutoContinue.Services;

namespace ClaudeAutoContinue;

public partial class MainWindow
{
    // ================================================================== History
    private readonly ObservableCollection<HistoryEntry> _historyView = new();
    private List<HistoryEntry> _historyAll = new();
    private long _historyLength = -1;

    private static long HistoryFileLength()
    {
        try { return File.Exists(AppPaths.HistoryPath) ? new FileInfo(AppPaths.HistoryPath).Length : 0; }
        catch { return 0; }
    }

    private void ReloadHistory()
    {
        _historyLength = HistoryFileLength();
        _historyAll = _history.ReadAll();
        _historyAll.Reverse(); // mais recentes primeiro
        ApplyHistoryFilter();
    }

    private void RefreshHistoryIfChanged()
    {
        if (HistoryFileLength() == _historyLength) return;
        ReloadHistory();
        if (MainTabs.SelectedIndex == 3) RefreshStats();
    }

    private void HistoryFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready || _applyingLanguage) return;
        ApplyHistoryFilter();
    }

    private static string TagOf(ComboBox c) => (c.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";

    private void ApplyHistoryFilter()
    {
        if (HistorySearchBox is null) return;
        var term = HistorySearchBox.Text.Trim();
        var ev = TagOf(HistoryEventCombo);
        var origin = TagOf(HistoryOriginCombo);
        _ = int.TryParse(TagOf(HistoryPeriodCombo), out var days);
        var since = days switch { 0 => DateTime.MinValue, 1 => DateTime.Today, _ => DateTime.Now.AddDays(-days) };

        var pendingIds = _queue
            .Where(q => q.Status is QueueStatus.Waiting or QueueStatus.Sending or QueueStatus.Uncertain)
            .Select(q => q.Id).ToHashSet();

        IEnumerable<HistoryEntry> q2 = _historyAll;
        if (ev == "Pending") q2 = q2.Where(h => pendingIds.Contains(h.MessageId));
        else if (ev.Length > 0) q2 = q2.Where(h => h.Event == ev);
        if (origin.Length > 0) q2 = q2.Where(h => h.Origin == origin);
        if (days > 0) q2 = q2.Where(h => DateTime.TryParse(h.Time, out var t) && t >= since);
        if (term.Length > 0)
            q2 = q2.Where(h => Contains(h.Text, term) || Contains(h.Detail, term) || Contains(h.Result, term) ||
                               Contains(h.MessageId, term) || Contains(h.FilesText, term) || Contains(h.Event, term) ||
                               Contains(h.EventDisplay, term) || Contains(h.ResultDisplay, term) || Contains(h.DetailDisplay, term));

        var selectedKey = (HistoryList.SelectedItem as HistoryEntry);
        _historyView.Clear();
        foreach (var h in q2) _historyView.Add(h);
        if (selectedKey is not null && _historyView.Contains(selectedKey)) HistoryList.SelectedItem = selectedKey;
        HistoryCountText.Text = Loc.T("h.count", _historyView.Count, _historyAll.Count);
    }

    private static bool Contains(string? haystack, string needle) =>
        haystack?.Contains(needle, StringComparison.OrdinalIgnoreCase) == true;

    private void HistoryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (HistoryList.SelectedItem is not HistoryEntry h) { HistoryDetailBox.Text = ""; return; }
        var sb = new StringBuilder();
        sb.AppendLine($"{Loc.T("h.id")}: {(string.IsNullOrEmpty(h.MessageId) ? "—" : h.MessageId)}");
        sb.AppendLine($"{h.Time} • {h.EventDisplay} • {h.OriginDisplay} • {h.ResultDisplay}" + (h.Attempt > 0 ? $" • {Loc.T("h.attempt", h.Attempt)}" : ""));
        if (!string.IsNullOrWhiteSpace(h.Detail)) sb.AppendLine(Loc.T("h.details") + ": " + h.DetailDisplay);
        if (!string.IsNullOrWhiteSpace(h.Text)) { sb.AppendLine(); sb.AppendLine(Loc.T("h.text") + ":"); sb.AppendLine(h.Text); }
        if (h.Files.Count > 0) { sb.AppendLine(); sb.AppendLine(Loc.T("h.att") + ": " + string.Join("; ", h.Files)); }

        if (!string.IsNullOrEmpty(h.MessageId))
        {
            var trail = _historyAll.Where(x => x.MessageId == h.MessageId).Reverse().ToList();
            if (trail.Count > 1)
            {
                sb.AppendLine();
                sb.AppendLine(Loc.T("h.trail"));
                foreach (var t in trail)
                    sb.AppendLine($"  {t.Time}  {t.EventDisplay}  {t.OriginDisplay}  {t.ResultDisplay}" + (t.Attempt > 0 ? $"  ({Loc.T("h.attempt", t.Attempt)})" : ""));
            }
        }
        HistoryDetailBox.Text = sb.ToString();
    }

    private void HistoryRefresh_Click(object sender, RoutedEventArgs e) => ReloadHistory();

    private static string Csv(string? v)
    {
        v ??= "";
        return v.IndexOfAny(new[] { ',', '"', '\n', '\r', ';' }) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }

    private void HistoryExport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Title = Loc.T("dlg.export"), Filter = "CSV (*.csv)|*.csv", FileName = $"claude-auto-continue-history-{DateTime.Now:yyyyMMdd-HHmm}.csv" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("Time,MessageId,Event,Origin,Attempt,Result,Text,Attachments,Details");
            foreach (var h in _historyView.Reverse())
                sb.AppendLine(string.Join(",", Csv(h.Time), Csv(h.MessageId), Csv(h.Event), Csv(h.Origin), h.Attempt, Csv(h.Result), Csv(h.Text), Csv(string.Join("; ", h.Files)), Csv(h.Detail)));
            File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true)); // BOM: o Excel abre os acentos corretamente
            Msg(Loc.T("x.exported", _historyView.Count), Loc.T("dlg.export"));
        }
        catch (Exception ex) { Msg(ex.Message, Loc.T("dlg.export"), MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void HistoryClear_Click(object sender, RoutedEventArgs e)
    {
        var r = Msg(Loc.T("x.clearq"), Loc.T("dlg.clearhist"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;
        _history.Clear();
        ReloadHistory();
        RefreshStats();
    }

    // ================================================================== Statistics
    private void StatsRefresh_Click(object sender, RoutedEventArgs e) => RefreshStats();

    private static bool IsSentEvent(HistoryEntry h) =>
        h.Event == "Sent" || (h.Event == "Resolved" && h.Result.StartsWith("Sent", StringComparison.OrdinalIgnoreCase));

    private void RefreshStats()
    {
        var all = _historyAll;
        DateTime When(HistoryEntry h) => DateTime.TryParse(h.Time, out var t) ? t : DateTime.MinValue;
        var sent = all.Where(IsSentEvent).ToList();
        var today = DateTime.Today;
        var rows = new List<KeyValuePair<string, string>>
        {
            new(Loc.T("k.queued"), all.Count(h => h.Event == "Queued").ToString()),
            new(Loc.T("k.sent"), sent.Count.ToString()),
            new(Loc.T("k.today"), sent.Count(h => When(h) >= today).ToString()),
            new(Loc.T("k.7d"), sent.Count(h => When(h) >= DateTime.Now.AddDays(-7)).ToString()),
            new(Loc.T("k.auto"), sent.Count(h => h.Origin == "Auto").ToString()),
            new(Loc.T("k.manual"), sent.Count(h => h.Origin == "Manual").ToString()),
            new(Loc.T("k.attempts"), all.Count(h => h.Event == "SendAttempt").ToString()),
            new(Loc.T("k.errors"), all.Count(h => h.Event == "Error").ToString()),
            new(Loc.T("k.uncertain"), all.Count(h => h.Event == "Uncertain").ToString()),
            new(Loc.T("k.limits"), all.Count(h => h.Event == "Limit").ToString()),
            new(Loc.T("k.clicks"), all.Count(h => h.Event == "Click").ToString()),
            new(Loc.T("k.waiting"), _queue.Count(q => q.Status == QueueStatus.Waiting).ToString()),
            new(Loc.T("k.awaiting"), _queue.Count(q => q.Status == QueueStatus.Uncertain).ToString()),
            new(Loc.T("k.ledger"), _ledger.ReadIds().Count.ToString()),
            new(Loc.T("k.session"), $"{_checks} / {_clicks}"),
            new(Loc.T("k.first"), all.Count > 0 ? all[^1].Time : "—"),
            new(Loc.T("k.last"), all.Count > 0 ? all[0].Time : "—"),
        };
        StatsList.ItemsSource = rows;
    }

    // ================================================================== Templates
    private readonly ObservableCollection<MessageTemplate> _templates = new();

    private void LoadTemplates()
    {
        foreach (var t in JsonFile.LoadOrNew<List<MessageTemplate>>(AppPaths.TemplatesPath)) _templates.Add(t);
    }

    private void SaveTemplates()
    {
        if (!JsonFile.Save(AppPaths.TemplatesPath, _templates.ToList())) AddUiLog("x.tplfail");
    }

    private void TemplateList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TemplateList.SelectedItem is MessageTemplate t)
        {
            TemplateNameBox.Text = t.Name;
            TemplateTextBox.Text = t.Text;
        }
    }

    private void TemplateNew_Click(object sender, RoutedEventArgs e)
    {
        TemplateList.SelectedItem = null;
        TemplateNameBox.Clear();
        TemplateTextBox.Clear();
        TemplateNameBox.Focus();
    }

    private void TemplateSave_Click(object sender, RoutedEventArgs e)
    {
        var name = TemplateNameBox.Text.Trim();
        if (name.Length == 0) { Msg(Loc.T("tp.needname"), Loc.T("dlg.tpl")); return; }
        if (TemplateList.SelectedItem is MessageTemplate current)
        {
            var index = _templates.IndexOf(current);
            var updated = new MessageTemplate { Id = current.Id, Name = name, Text = TemplateTextBox.Text };
            _templates[index] = updated; // substituir força a atualização da lista
            TemplateList.SelectedItem = updated;
        }
        else
        {
            var created = new MessageTemplate { Name = name, Text = TemplateTextBox.Text };
            _templates.Add(created);
            TemplateList.SelectedItem = created;
        }
        SaveTemplates();
    }

    private void TemplateDelete_Click(object sender, RoutedEventArgs e)
    {
        if (TemplateList.SelectedItem is not MessageTemplate t) return;
        if (Msg(Loc.T("tp.del", t.Name), Loc.T("dlg.tpl"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _templates.Remove(t);
        TemplateNameBox.Clear();
        TemplateTextBox.Clear();
        SaveTemplates();
    }

    private void TemplateUse_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TemplateTextBox.Text)) return;
        ComposeTextBox.Text = TemplateTextBox.Text;
        MainTabs.SelectedIndex = 1;
        ComposeTextBox.Focus();
    }

    private void TemplateQueue_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TemplateTextBox.Text)) { Msg(Loc.T("tp.empty"), Loc.T("dlg.tpl")); return; }
        if (EnqueueMessage(TemplateTextBox.Text.Trim(), new List<string>(), "Manual"))
            SettingsFeedbackText.Text = Loc.T("tp.added");
    }

    // ================================================================== About
    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataDir}\"") { UseShellExecute = true }); }
        catch (Exception ex) { Msg(ex.Message, Loc.T("dlg.about"), MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = Path.GetDirectoryName(AppPaths.WatcherLogPath)!;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { Msg(ex.Message, Loc.T("dlg.about"), MessageBoxButton.OK, MessageBoxImage.Error); }
    }
}
