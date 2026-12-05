using System.Windows;
using System.Windows.Controls;
using ClaudeAutoContinue.Services;

namespace ClaudeAutoContinue;

public partial class MainWindow
{
    private sealed record LanguageOption(string Code, string Name);
    private static readonly LanguageOption[] SupportedLanguages =
    {
        new("en", "English"), new("pt", "Português"), new("pt-BR", "Português (Brasil)"), new("fr", "Français"),
        new("es", "Español"), new("ar", "العربية"), new("pl", "Polski"), new("el", "Ελληνικά"),
        new("tr", "Türkçe"), new("sv", "Svenska"), new("ru", "Русский"), new("uk", "Українська"),
        new("de", "Deutsch"), new("it", "Italiano"), new("nl", "Nederlands"), new("ja", "日本語"),
        new("ko", "한국어"), new("zh", "中文"), new("cs", "Čeština"), new("ro", "Română"),
        new("hu", "Magyar"), new("id", "Bahasa Indonesia")
    };

    private bool _applyingLanguage;

    /// <summary>
    /// Traduz TODA a interface: menus, separadores, botões, caixas de grupo, cabeçalhos das listas, listas de opções,
    /// textos de estado, «Recent activity», histórico, estatísticas, bandeja do sistema, notificações e diálogos.
    /// Os elementos estáticos do XAML têm um Uid com a chave de tradução (ficheiros Lang\*.txt).
    /// </summary>
    private void ApplyLanguage(string code)
    {
        _applyingLanguage = true;
        try
        {
            Loc.SetLanguage(code);
            FlowDirection = code == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            Title = AppInfo.Name;
            AboutNameText.Text = AppInfo.Name;

            TranslateTree(this);
            TranslateColumns();
            TranslateNumberCombos();
            ReselectComboItems();
            _tray?.ApplyLanguage();
            RefreshLanguageDependentTexts();
        }
        finally { _applyingLanguage = false; }

        if (_ready)
        {
            ReloadHistory();
            RefreshStats();
        }
    }

    private static void TranslateTree(DependencyObject node)
    {
        if (node is UIElement ui && !string.IsNullOrEmpty(ui.Uid) && Loc.Has(ui.Uid))
            ApplyText(node, Loc.T(ui.Uid));
        foreach (var child in LogicalTreeHelper.GetChildren(node))
            if (child is DependencyObject d) TranslateTree(d);
    }

    private static void ApplyText(DependencyObject target, string text)
    {
        switch (target)
        {
            case TextBlock tb: tb.Text = text; break;
            case MenuItem mi: mi.Header = text; break;
            case HeaderedContentControl hc: hc.Header = text; break;   // TabItem, GroupBox
            case ContentControl cc: cc.Content = text; break;          // Button, CheckBox, ComboBoxItem
        }
    }

    private static void SetColumns(ListView list, params string[] keys)
    {
        if (list.View is not GridView grid) return;
        for (var i = 0; i < keys.Length && i < grid.Columns.Count; i++)
            grid.Columns[i].Header = Loc.T(keys[i]);
    }

    private void TranslateColumns()
    {
        SetColumns(QueueList, "c.msg", "c.details", "c.status");
        SetColumns(HistoryList, "c.time", "c.msg", "c.event", "c.origin", "c.try", "c.result", "c.textdet");
        SetColumns(StatsList, "c.metric", "c.value");
        SetColumns(TemplateList, "c.name", "c.text");
    }

    private void TranslateNumberCombos()
    {
        foreach (var combo in new[] { IntervalCombo, BufferCombo })
            foreach (var o in combo.Items)
                if (o is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var n))
                    item.Content = ReferenceEquals(combo, BufferCombo) && n == 0 ? Loc.T("n.nodelay") : Loc.T("n.seconds", n);
    }

    /// <summary>O texto mostrado na caixa fechada de um ComboBox só se atualiza quando a seleção muda.</summary>
    private void ReselectComboItems()
    {
        foreach (var combo in new[] { IntervalCombo, BufferCombo, HistoryEventCombo, HistoryOriginCombo, HistoryPeriodCombo })
        {
            var index = combo.SelectedIndex;
            if (index < 0) continue;
            combo.SelectedIndex = -1;
            combo.SelectedIndex = index;
        }
    }

    /// <summary>Textos calculados em código (estado, listas, versão, etc.) que têm de ser refeitos ao mudar de idioma.</summary>
    private void RefreshLanguageDependentTexts()
    {
        MainStateText.Text = _mainText();
        SubStateText.Text = _subText();
        StatusLabel.Text = Loc.T(_statusKey);
        SetRunningUi(IsMonitoring);
        if (_resetAt is null) ResetTimeText.Text = Loc.T("r.none");
        AboutVersionText.Text = Loc.T("a.ver", _versionText);
        ThemeCurrentText.Text = Loc.T("t.current", Loc.T(_settings.Theme == "white" ? "th.white" : "th.black"));
        UpdateStartupStatusTexts();
        UpdateQueueCount();
        QueueList.Items.Refresh();
        RefreshLogLanguage();
    }
}
