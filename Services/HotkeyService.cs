using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace ClaudeAutoContinue.Services;

internal static class HotkeyParser
{
    public const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4, ModNoRepeat = 0x4000;

    // Combinações reservadas pelo Windows, pelo Electron/Claude Desktop ou por atalhos de edição universais.
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "Ctrl+Alt+Delete", "Ctrl+Shift+Escape", "Ctrl+Alt+Tab", "Alt+Tab", "Alt+F4", "Alt+Escape", "Alt+Space",
        "Ctrl+Alt+Space",                      // Quick Entry do Claude Desktop (predefinição)
        "Ctrl+Shift+I", "Ctrl+Shift+C", "Ctrl+Shift+R", "Ctrl+Shift+N", "Ctrl+Shift+T", "Ctrl+Shift+W",
        "Ctrl+Shift+Q", "Ctrl+Shift+V", "Ctrl+Shift+Z", "Ctrl+Shift+Tab", "Alt+Shift+Tab"
    };

    public static bool TryParse(string? text, out uint mods, out uint vk, out string error)
    {
        mods = 0; vk = 0; error = "";
        if (string.IsNullOrWhiteSpace(text)) { error = Loc.T("he.empty"); return false; }

        Key? key = null;
        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= ModControl; break;
                case "alt": mods |= ModAlt; break;
                case "shift": mods |= ModShift; break;
                case "win": case "windows": error = Loc.T("he.reserved", "Win"); return false;
                default:
                    if (key is not null) { error = Loc.T("he.invalid"); return false; }
                    if (raw.Length == 1 && char.IsDigit(raw[0])) key = Key.D0 + (raw[0] - '0');
                    else if (Enum.TryParse<Key>(raw, true, out var k)) key = k;
                    else { error = Loc.T("he.invalid"); return false; }
                    break;
            }
        }
        if (key is null) { error = Loc.T("he.invalid"); return false; }
        if (IsModifierKey(key.Value)) { error = Loc.T("he.invalid"); return false; }

        var modCount = ((mods & ModControl) != 0 ? 1 : 0) + ((mods & ModAlt) != 0 ? 1 : 0) + ((mods & ModShift) != 0 ? 1 : 0);
        if (modCount < 2) { error = Loc.T("he.two"); return false; }

        var canonical = Format(mods, key.Value);
        if (Reserved.Contains(canonical)) { error = Loc.T("he.reserved", canonical); return false; }

        // Ctrl+Alt equivale a AltGr em muitos teclados (PT, NL, DE, FR...) e escreve caracteres.
        if (mods == (ModControl | ModAlt) && (key.Value is >= Key.A and <= Key.Z || key.Value is >= Key.D0 and <= Key.D9))
        { error = Loc.T("he.altgr"); return false; }

        vk = (uint)KeyInterop.VirtualKeyFromKey(key.Value);
        if (vk == 0) { error = Loc.T("he.invalid"); return false; }
        return true;
    }

    public static bool IsModifierKey(Key k) => k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
        or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System or Key.None or Key.DeadCharProcessed or Key.ImeProcessed;

    public static string Format(uint mods, Key key)
    {
        var parts = new List<string>();
        if ((mods & ModControl) != 0) parts.Add("Ctrl");
        if ((mods & ModAlt) != 0) parts.Add("Alt");
        if ((mods & ModShift) != 0) parts.Add("Shift");
        parts.Add((key >= Key.D0 && key <= Key.D9) ? ((int)(key - Key.D0)).ToString() : key.ToString());
        return string.Join("+", parts);
    }

    public static uint ModsFrom(ModifierKeys m)
    {
        uint r = 0;
        if (m.HasFlag(ModifierKeys.Control)) r |= ModControl;
        if (m.HasFlag(ModifierKeys.Alt)) r |= ModAlt;
        if (m.HasFlag(ModifierKeys.Shift)) r |= ModShift;
        return r;
    }
}

/// <summary>Atalhos globais (RegisterHotKey) numa janela só de mensagens: funcionam com a janela principal oculta.</summary>
internal sealed class HotkeyService : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const int WM_HOTKEY = 0x0312;
    private static readonly IntPtr HWND_MESSAGE = new(-3);
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _actions = new();
    private int _nextId = 0x4100;

    public HotkeyService()
    {
        var p = new HwndSourceParameters("ClaudeAutoContinue.Hotkeys") { ParentWindow = HWND_MESSAGE, Width = 0, Height = 0, WindowStyle = 0 };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
    }

    public void UnregisterAll()
    {
        foreach (var id in _actions.Keys.ToList()) UnregisterHotKey(_source.Handle, id);
        _actions.Clear();
    }

    /// <summary>Regista todos os atalhos. Devolve, por nome, a mensagem de erro (vazia = registado).</summary>
    public Dictionary<string, string> ApplyAll(IEnumerable<(string Name, string Combo, Action Action)> items)
    {
        UnregisterAll();
        var result = new Dictionary<string, string>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, combo, action) in items)
        {
            if (!HotkeyParser.TryParse(combo, out var mods, out var vk, out var error)) { result[name] = error; continue; }
            if (!used.Add(combo)) { result[name] = Loc.T("he.dup"); continue; }
            var id = _nextId++;
            if (!RegisterHotKey(_source.Handle, id, mods | HotkeyParser.ModNoRepeat, vk))
            {
                result[name] = Loc.T("he.inuse");
                continue;
            }
            _actions[id] = action;
            result[name] = "";
        }
        return result;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _actions.TryGetValue(wParam.ToInt32(), out var action))
        {
            handled = true;
            try { action(); } catch { }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
