using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using ClaudeAutoContinue.Services;

namespace ClaudeAutoContinue;

public partial class MainWindow
{
    private const string SenderLockName = @"Local\ClaudeAutoContinue.SenderLock";
    private bool _queueLoadFailed;
    private bool _prompting;
    private readonly HashSet<string> _promptedIds = new();

    // ------------------------------------------------------------------ rascunho / anexos

    private void AttachFilesButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = Loc.T("x.selfiles"), Multiselect = true, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        foreach (var file in dialog.FileNames)
            if (!_draftFiles.Contains(file, StringComparer.OrdinalIgnoreCase)) _draftFiles.Add(file);
        UpdateDraftFilesText();
    }

    private void UpdateDraftFilesText()
    {
        SelectedFilesText.Text = _draftFiles.Count == 0
            ? Loc.T("t.nofiles")
            : string.Join(Environment.NewLine, _draftFiles.Select(Path.GetFileName));
    }

    /// <summary>Copia os anexos para a pasta de dados: a fila sobrevive mesmo que os originais sejam movidos ou apagados.</summary>
    private static List<string> CopyAttachments(string id, IEnumerable<string> sources)
    {
        var dir = Path.Combine(AppPaths.AttachmentsDir, id);
        Directory.CreateDirectory(dir);
        var result = new List<string>();
        foreach (var src in sources)
        {
            var name = Path.GetFileName(src);
            var target = Path.Combine(dir, name);
            var n = 1;
            while (File.Exists(target))
                target = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(name)} ({n++}){Path.GetExtension(name)}");
            File.Copy(src, target, overwrite: false);
            result.Add(target);
        }
        return result;
    }

    private static void DeleteAttachments(string id)
    {
        try
        {
            var dir = Path.Combine(AppPaths.AttachmentsDir, id);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch { }
    }

    private void AddQueueButton_Click(object sender, RoutedEventArgs e)
    {
        var message = ComposeTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(message) && _draftFiles.Count == 0)
        {
            Msg(Loc.T("x.writeorattach"), Loc.T("dlg.queue"));
            return;
        }
        if (EnqueueMessage(message, _draftFiles.ToList(), "Manual"))
        {
            ComposeTextBox.Clear();
            _draftFiles.Clear();
            UpdateDraftFilesText();
        }
    }

    private bool EnqueueMessage(string text, List<string> sourceFiles, string origin)
    {
        var id = Guid.NewGuid().ToString("N");
        List<string> stored;
        try { stored = CopyAttachments(id, sourceFiles); }
        catch (Exception ex)
        {
            DeleteAttachments(id);
            Msg(Loc.T("x.attstore", ex.Message), Loc.T("dlg.queue"), MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        var entry = new QueueEntry { Id = id, Text = text, Files = stored, Status = QueueStatus.Waiting, CreatedAt = DateTimeOffset.Now };
        _queue.Add(entry);
        SaveQueue();
        UpdateQueueCount();
        _history.Append(new HistoryEntry
        {
            MessageId = id, Event = "Queued", Origin = origin, Result = "Waiting", Text = text,
            Files = sourceFiles.Select(Path.GetFileName).Where(n => n is not null).Select(n => n!).ToList(),
            Detail = "Added to the queue (position " + _queue.Count + ")"
        });
        AddUiLog("x.msgadded");
        return true;
    }

    // ------------------------------------------------------------------ operações sobre a fila

    private void RemoveQueueButton_Click(object sender, RoutedEventArgs e)
    {
        if (QueueList.SelectedItem is not QueueEntry selected) return;
        if (selected.Status is QueueStatus.Sending or QueueStatus.Sent or QueueStatus.Uncertain)
        {
            Msg(Loc.T("x.onlyremove"), Loc.T("dlg.queue"));
            return;
        }
        _queue.Remove(selected);
        DeleteAttachments(selected.Id);
        SaveQueue();
        UpdateQueueCount();
        _history.Append(new HistoryEntry { MessageId = selected.Id, Event = "Removed", Origin = "Manual", Result = "Removed", Text = selected.Text });
    }

    private void MoveQueueUpButton_Click(object sender, RoutedEventArgs e) => MoveQueue(-1);
    private void MoveQueueDownButton_Click(object sender, RoutedEventArgs e) => MoveQueue(1);

    private void MoveQueue(int delta)
    {
        if (QueueList.SelectedItem is not QueueEntry item) return;
        var index = _queue.IndexOf(item);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= _queue.Count) return;
        if (item.Status != QueueStatus.Waiting || _queue[target].Status != QueueStatus.Waiting) return;
        _queue.Move(index, target);
        QueueList.SelectedItem = item;
        SaveQueue();
    }

    private void ClearSentButton_Click(object sender, RoutedEventArgs e)
    {
        var sent = _queue.Where(q => q.Status == QueueStatus.Sent).ToList();
        foreach (var item in sent) { _queue.Remove(item); DeleteAttachments(item.Id); }
        SaveQueue();
        UpdateQueueCount();
    }

    private void SendNowButton_Click(object sender, RoutedEventArgs e)
    {
        if (QueueList.SelectedItem is not QueueEntry item || item.Status != QueueStatus.Waiting)
        {
            Msg(Loc.T("x.selwait"), Loc.T("dlg.queue"));
            return;
        }
        if (IsSenderRunning())
        {
            Msg(Loc.T("x.inprog"), Loc.T("dlg.queue"));
            return;
        }
        var script = Path.Combine(AppContext.BaseDirectory, "windows", "queue-sender.ps1");
        if (!File.Exists(script)) { Msg(Loc.T("x.nosender"), Loc.T("dlg.queue"), MessageBoxButton.OK, MessageBoxImage.Error); return; }
        SaveQueue();
        try
        {
            var psi = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = AppContext.BaseDirectory };
            foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-QueuePath", AppPaths.QueuePath, "-OnlyId", item.Id, "-Origin", "Manual" })
                psi.ArgumentList.Add(a);
            Process.Start(psi)?.Dispose();
            AddUiLog("x.manualstart");
        }
        catch (Exception ex) { ReportError(Loc.T("x.nosendstart", ex.Message)); }
    }

    private void MarkSentButton_Click(object sender, RoutedEventArgs e)
    {
        if (QueueList.SelectedItem is not QueueEntry item || item.Status is not (QueueStatus.Uncertain or QueueStatus.Error))
        {
            Msg(Loc.T("x.selerr"), Loc.T("dlg.queue"));
            return;
        }
        ResolveAsSent(item);
    }

    private void RequeueButton_Click(object sender, RoutedEventArgs e)
    {
        if (QueueList.SelectedItem is not QueueEntry item || item.Status is not (QueueStatus.Uncertain or QueueStatus.Error))
        {
            Msg(Loc.T("x.selerr"), Loc.T("dlg.queue"));
            return;
        }
        Requeue(item);
    }

    private void ResolveAsSent(QueueEntry item)
    {
        item.Status = QueueStatus.Sent;
        item.SentAt ??= DateTimeOffset.Now;
        item.Error = null;
        _ledger.Record(item.Id, "user-confirmed");
        SaveQueue(syncFromDisk: false);
        UpdateQueueCount();
        _history.Append(new HistoryEntry
        {
            MessageId = item.Id, Event = "Resolved", Origin = "Manual", Result = "Sent (user confirmed)",
            Attempt = item.Attempts, Text = item.Text, Files = item.Files.Select(f => Path.GetFileName(f)).ToList(),
            Detail = "The user confirmed that the message had been sent."
        });
    }

    private void Requeue(QueueEntry item)
    {
        if (_ledger.ReadIds().Contains(item.Id))
        {
            var r = Msg(Loc.T("x.dupq"), Loc.T("dlg.dup"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
            List<string> copies;
            var newId = Guid.NewGuid().ToString("N");
            try { copies = CopyAttachments(newId, item.Files.Where(File.Exists)); }
            catch (Exception ex) { Msg(Loc.T("x.attcopy", ex.Message), Loc.T("dlg.queue"), MessageBoxButton.OK, MessageBoxImage.Error); return; }
            _queue.Add(new QueueEntry { Id = newId, Text = item.Text, Files = copies, Status = QueueStatus.Waiting });
            SaveQueue(syncFromDisk: false);
            UpdateQueueCount();
            _history.Append(new HistoryEntry { MessageId = newId, Event = "Queued", Origin = "Manual", Result = "Waiting", Text = item.Text, Detail = "New copy of " + item.Id[..8] });
            return;
        }
        item.Status = QueueStatus.Waiting;
        item.Error = null;
        SaveQueue(syncFromDisk: false);
        UpdateQueueCount();
        _history.Append(new HistoryEntry
        {
            MessageId = item.Id, Event = "Resolved", Origin = "Manual", Result = "Re-queued", Attempt = item.Attempts,
            Text = item.Text, Detail = "The user confirmed that the message was NOT sent and queued it again."
        });
    }

    // ------------------------------------------------------------------ persistência / recuperação

    private void LoadQueue()
    {
        List<QueueEntry>? loaded = null;
        for (var i = 0; i < 2 && loaded is null; i++)
        {
            try { loaded = _queueStore.Load(); }
            catch (JsonException)
            {
                // Ficheiro corrompido: preserva uma cópia e continua com fila vazia (nunca apaga em silêncio).
                try { File.Copy(AppPaths.QueuePath, Path.Combine(AppPaths.DataDir, $"queue.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true); } catch { }
                loaded = new List<QueueEntry>();
                AddUiLog("x.queuedamaged");
            }
            catch (IOException) { }
            if (loaded is null) Thread.Sleep(300);
        }

        if (loaded is null)
        {
            _queueLoadFailed = true;
            AddUiLog("x.queueunread");
            UpdateQueueCount();
            return;
        }

        foreach (var item in loaded) _queue.Add(item);
        UpdateQueueCount();

        // Qualquer item deixado em "A enviar" (reinício/falha a meio do envio) nunca é reenviado automaticamente.
        RecoverInterruptedSends(startup: true);
    }

    private void SaveQueue(bool syncFromDisk = true)
    {
        if (_queueLoadFailed)
        {
            // Tenta recuperar a leitura antes de voltar a escrever, para não sobrepor dados.
            try
            {
                var again = _queueStore.Load();
                if (again is null) return;
                foreach (var item in again) if (_queue.All(q => q.Id != item.Id)) _queue.Add(item);
                _queueLoadFailed = false;
            }
            catch { return; }
        }
        if (syncFromDisk) SyncQueueFromDisk();
        if (!_queueStore.Save(_queue)) AddUiLog("x.queuebusy");
    }

    /// <summary>O motor PowerShell atualiza estados no ficheiro; a memória só adota progressos do motor.</summary>
    private bool SyncQueueFromDisk()
    {
        List<QueueEntry>? disk;
        try { disk = _queueStore.Load(); } catch { return false; }
        if (disk is null) return false;
        var changed = false;
        foreach (var d in disk)
        {
            var cur = _queue.FirstOrDefault(q => q.Id == d.Id);
            if (cur is null) continue;
            if (cur.Status is QueueStatus.Waiting or QueueStatus.Sending && cur.Status != d.Status)
            {
                cur.Status = d.Status; changed = true;
            }
            if (d.Attempts > cur.Attempts) { cur.Attempts = d.Attempts; changed = true; }
            if (d.SentAt is not null && cur.SentAt is null) { cur.SentAt = d.SentAt; changed = true; }
            if (!string.IsNullOrEmpty(d.Error) && cur.Error != d.Error && cur.Status != QueueStatus.Waiting) { cur.Error = d.Error; changed = true; }
        }
        return changed;
    }

    private void RefreshQueueFromDisk()
    {
        if ((DateTime.Now - _lastQueueRead).TotalSeconds < 2 || !File.Exists(AppPaths.QueuePath)) return;
        _lastQueueRead = DateTime.Now;
        if (SyncQueueFromDisk())
        {
            UpdateQueueCount();
            if (IsVisible) Dispatcher.InvokeAsync(PromptUncertainMessages);
        }
    }

    private void UpdateQueueCount()
    {
        QueueCountText.Text = Loc.T("q.count", _queue.Count, _queue.Count(q => q.Status == QueueStatus.Waiting)) +
            (_queue.Any(q => q.Status == QueueStatus.Uncertain) ? Loc.T("q.confirm", _queue.Count(q => q.Status == QueueStatus.Uncertain)) : "");
    }

    private static bool IsSenderRunning()
    {
        try
        {
            if (Mutex.TryOpenExisting(SenderLockName, out var m)) { m.Dispose(); return true; }
        }
        catch { }
        return false;
    }

    /// <summary>
    /// Mensagens que ficaram em "A enviar" sem confirmação passam a "Incerta": nunca são reenviadas sozinhas.
    /// Só corre se nenhum envio estiver realmente em curso.
    /// </summary>
    private void RecoverInterruptedSends(bool startup = false)
    {
        if (!startup && IsSenderRunning()) return;
        var changed = false;
        foreach (var item in _queue.Where(q => q.Status == QueueStatus.Sending).ToList())
        {
            item.Status = QueueStatus.Uncertain;
            item.Error = "The send was interrupted before it could be confirmed."; // texto de dados: traduzido ao mostrar (Loc.Data)
            changed = true;
            _history.Append(new HistoryEntry
            {
                MessageId = item.Id, Event = "Uncertain", Origin = "Auto", Result = "Uncertain", Attempt = item.Attempts,
                Text = item.Text, Detail = item.Error
            });
        }
        if (changed) { SaveQueue(syncFromDisk: false); UpdateQueueCount(); }
    }

    /// <summary>Pergunta ao utilizador o que aconteceu a cada mensagem de resultado incerto.</summary>
    private void PromptUncertainMessages()
    {
        if (_prompting || !IsVisible || _exiting) return;
        _prompting = true;
        try
        {
            foreach (var item in _queue.Where(q => q.Status == QueueStatus.Uncertain && !_promptedIds.Contains(q.Id)).ToList())
            {
                _promptedIds.Add(item.Id);
                var preview = item.Preview + (item.Files.Count > 0 ? "\n" + Loc.T("x.attn", item.Files.Count) : "");
                var r = MessageBox.Show(this, Loc.T("x.uncertain", preview),
                    Loc.T("dlg.confirm"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (r == MessageBoxResult.Yes) ResolveAsSent(item);
                else if (r == MessageBoxResult.No) Requeue(item);
            }
        }
        finally { _prompting = false; }
    }
}
