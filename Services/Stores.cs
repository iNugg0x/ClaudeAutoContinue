using System.IO;
using System.Text;
using System.Text.Json;

namespace ClaudeAutoContinue.Services;

/// <summary>Mutex partilhado com queue-sender.ps1 para que a app e o motor não escrevam a fila em simultâneo.</summary>
internal static class QueueLock
{
    public const string Name = @"Local\ClaudeAutoContinue.QueueLock";

    public static T Run<T>(Func<T> action, T fallback)
    {
        Mutex? mutex = null;
        var held = false;
        try
        {
            mutex = new Mutex(false, Name);
            try { held = mutex.WaitOne(3000); }
            catch (AbandonedMutexException) { held = true; }
            if (!held) return fallback;
            return action();
        }
        catch (IOException) { return fallback; }
        finally
        {
            if (held) { try { mutex!.ReleaseMutex(); } catch { } }
            mutex?.Dispose();
        }
    }
}

internal sealed class QueueStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    /// <summary>Devolve null se não foi possível ler (bloqueio/IO): nunca confundir "falhou" com "fila vazia".
    /// Lança JsonException se o ficheiro estiver corrompido.</summary>
    public List<QueueEntry>? Load()
    {
        return QueueLock.Run<List<QueueEntry>?>(() =>
        {
            if (!File.Exists(AppPaths.QueuePath)) return new List<QueueEntry>();
            var text = File.ReadAllText(AppPaths.QueuePath, Encoding.UTF8).TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(text)) return new List<QueueEntry>();
            return JsonSerializer.Deserialize<List<QueueEntry>>(text, JsonOpts.Options) ?? new List<QueueEntry>();
        }, null);
    }

    /// <summary>Escrita atómica: ficheiro temporário + substituição.</summary>
    public bool Save(IEnumerable<QueueEntry> items)
    {
        var snapshot = items.ToList();
        return QueueLock.Run(() =>
        {
            AppPaths.EnsureDirs();
            var temp = AppPaths.QueuePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(snapshot, JsonOpts.Options), Utf8NoBom);
            File.Move(temp, AppPaths.QueuePath, true);
            return true;
        }, false);
    }
}

internal sealed class HistoryStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly object Gate = new();

    public void Append(HistoryEntry entry)
    {
        try
        {
            AppPaths.EnsureDirs();
            var line = JsonSerializer.Serialize(entry, JsonOpts.Compact) + "\n";
            lock (Gate)
            {
                using var fs = new FileStream(AppPaths.HistoryPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                var bytes = Utf8NoBom.GetBytes(line);
                fs.Write(bytes, 0, bytes.Length);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public List<HistoryEntry> ReadAll()
    {
        var list = new List<HistoryEntry>();
        if (!File.Exists(AppPaths.HistoryPath)) return list;
        try
        {
            using var fs = new FileStream(AppPaths.HistoryPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(fs, Encoding.UTF8);
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                line = line.Trim('\uFEFF', ' ', '\t');
                if (line.Length == 0) continue;
                try
                {
                    var e = JsonSerializer.Deserialize<HistoryEntry>(line, JsonOpts.Compact);
                    if (e is not null) list.Add(e);
                }
                catch (JsonException) { /* linha corrompida: ignorar, o resto continua legível */ }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return list;
    }

    public void Clear()
    {
        try { lock (Gate) { if (File.Exists(AppPaths.HistoryPath)) File.Delete(AppPaths.HistoryPath); } }
        catch (IOException) { }
    }
}

/// <summary>Registo append-only dos envios confirmados. Nunca é apagado pela interface.</summary>
internal sealed class SentLedger
{
    public HashSet<string> ReadIds()
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(AppPaths.LedgerPath)) return ids;
        try
        {
            using var fs = new FileStream(AppPaths.LedgerPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(fs, Encoding.UTF8);
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                line = line.Trim('\uFEFF', ' ', '\t');
                if (line.Length == 0) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    if (doc.RootElement.TryGetProperty("id", out var id) && id.GetString() is string s) ids.Add(s);
                }
                catch (JsonException) { }
            }
        }
        catch (IOException) { }
        return ids;
    }

    public void Record(string id, string how)
    {
        try
        {
            AppPaths.EnsureDirs();
            var line = JsonSerializer.Serialize(new { id, time = DateTimeOffset.Now.ToString("o"), how }, JsonOpts.Compact) + "\n";
            using var fs = new FileStream(AppPaths.LedgerPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            var bytes = new UTF8Encoding(false).GetBytes(line);
            fs.Write(bytes, 0, bytes.Length);
        }
        catch (IOException) { }
    }
}

internal static class JsonFile
{
    public static T LoadOrNew<T>(string path) where T : new()
    {
        try
        {
            if (!File.Exists(path)) return new T();
            var text = File.ReadAllText(path, Encoding.UTF8).TrimStart('\uFEFF');
            return JsonSerializer.Deserialize<T>(text, JsonOpts.Options) ?? new T();
        }
        catch { return new T(); }
    }

    public static bool Save<T>(string path, T value)
    {
        try
        {
            AppPaths.EnsureDirs();
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, JsonOpts.Options), new UTF8Encoding(false));
            File.Move(temp, path, true);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
