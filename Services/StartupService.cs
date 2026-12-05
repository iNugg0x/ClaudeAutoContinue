using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ClaudeAutoContinue.Services;

/// <summary>
/// Arranque com o Windows através da chave HKCU\...\Run (suportada, por utilizador, sem administrador),
/// e arranque/gestão do Claude Desktop sem alterar ficheiros do Claude.
/// </summary>
internal static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string AppValueName = "ClaudeAutoContinue";
    public const string ClaudeValueName = "ClaudeAutoContinue.StartClaudeDesktop";
    public const string MinimizedArg = "--minimized";
    public const string StartClaudeOnlyArg = "--start-claude-only";

    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    private const int SW_SHOWMINNOACTIVE = 7;

    // ---------- Run key ----------
    private static string? ReadRun(string name)
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(RunKey, false); return k?.GetValue(name) as string; }
        catch { return null; }
    }

    private static void WriteRun(string name, string? value)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey) ?? throw new InvalidOperationException(Loc.T("u.reg"));
        if (value is null) k.DeleteValue(name, false); else k.SetValue(name, value);
    }

    private static string ExePath() =>
        Environment.ProcessPath is { Length: > 0 } p ? p : throw new InvalidOperationException(Loc.T("u.exe"));

    public static bool IsAppStartupEnabled() => !string.IsNullOrWhiteSpace(ReadRun(AppValueName));
    public static bool IsClaudeStartupEnabled() => !string.IsNullOrWhiteSpace(ReadRun(ClaudeValueName));

    public static string AppCommand() => $"\"{ExePath()}\" {MinimizedArg}";
    public static string ClaudeCommand() => $"\"{ExePath()}\" {StartClaudeOnlyArg}";

    public static void SetAppStartup(bool enabled) => WriteRun(AppValueName, enabled ? AppCommand() : null);
    public static void SetClaudeStartup(bool enabled) => WriteRun(ClaudeValueName, enabled ? ClaudeCommand() : null);

    /// <summary>Mantém as entradas existentes válidas se o .exe mudou de pasta ou vinha da versão anterior (sem --minimized).</summary>
    public static void RefreshEntries()
    {
        try
        {
            if (IsAppStartupEnabled() && ReadRun(AppValueName) != AppCommand()) WriteRun(AppValueName, AppCommand());
            if (IsClaudeStartupEnabled() && ReadRun(ClaudeValueName) != ClaudeCommand()) WriteRun(ClaudeValueName, ClaudeCommand());
        }
        catch { }
    }

    // ---------- Claude Desktop ----------
    public static bool IsClaudeRunning() => ClaudeProcesses().Count > 0;

    private static List<Process> ClaudeProcesses()
    {
        var list = new List<Process>();
        foreach (var p in Process.GetProcessesByName("claude"))
        {
            try
            {
                var path = p.MainModule?.FileName ?? "";
                if (path.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase)) { list.Add(p); continue; }
            }
            catch { /* acesso negado a processos protegidos */ }
            p.Dispose();
        }
        return list;
    }

    /// <summary>Descobre o AppUserModelID do Claude Desktop (Microsoft Store) com os cmdlets do Windows.</summary>
    public static async Task<string?> DiscoverClaudeAumidAsync()
    {
        const string script = @"
$ErrorActionPreference='SilentlyContinue'
$id = (Get-StartApps | Where-Object { $_.Name -eq 'Claude' } | Select-Object -First 1).AppID
if (-not $id) {
  $pkg = Get-AppxPackage -Name '*Claude*' | Select-Object -First 1
  if ($pkg) {
    $app = (Get-AppxPackageManifest $pkg).Package.Applications.Application | Select-Object -First 1
    if ($app) { $id = $pkg.PackageFamilyName + '!' + $app.Id }
  }
}
if ($id) { Write-Output $id }";
        try
        {
            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy"); psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-EncodedCommand"); psi.ArgumentList.Add(encoded);
            using var proc = Process.Start(psi);
            if (proc is null) return null;
            var output = await proc.StandardOutput.ReadToEndAsync();
            if (!proc.WaitForExit(20000)) { try { proc.Kill(true); } catch { } return null; }
            var id = output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return string.IsNullOrWhiteSpace(id) ? null : id;
        }
        catch { return null; }
    }

    /// <summary>
    /// Garante que o Claude Desktop está em execução. Usa o mecanismo normal do Windows (shell:AppsFolder);
    /// o Claude é de instância única, por isso nunca abre duas janelas. Opcionalmente minimiza a janela
    /// (API normal de janelas, sem tocar em ficheiros do Claude).
    /// </summary>
    public static async Task<(bool Ok, string Message)> EnsureClaudeRunningAsync(string? aumid, bool minimize, CancellationToken ct = default)
    {
        Semaphore? gate = null; // semáforo (não é afinado a uma thread) porque há awaits entre Wait e Release
        var held = false;
        try
        {
            gate = new Semaphore(1, 1, @"Local\ClaudeAutoContinue.ClaudeLaunch");
            held = gate.WaitOne(15000);
            if (!held) return (false, Loc.T("u.another"));

            var already = IsClaudeRunning();
            if (!already)
            {
                aumid ??= await DiscoverClaudeAumidAsync();
                if (string.IsNullOrWhiteSpace(aumid)) return (false, Loc.T("u.nofound"));
                var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                psi.ArgumentList.Add($@"shell:AppsFolder\{aumid}");
                Process.Start(psi)?.Dispose();
            }

            // Aguarda até 45 s pelo processo/janela do Claude (confirma que está mesmo em execução).
            var deadline = DateTime.UtcNow.AddSeconds(45);
            var minimized = false;
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            {
                var procs = ClaudeProcesses();
                try
                {
                    if (procs.Count > 0)
                    {
                        if (!minimize || already) return (true, already ? Loc.T("u.already") : Loc.T("u.running"));
                        foreach (var p in procs)
                        {
                            p.Refresh();
                            if (p.MainWindowHandle != IntPtr.Zero && IsWindowVisible(p.MainWindowHandle))
                            {
                                ShowWindowAsync(p.MainWindowHandle, SW_SHOWMINNOACTIVE);
                                minimized = true;
                            }
                        }
                        if (minimized) return (true, Loc.T("u.minimized"));
                    }
                }
                finally { foreach (var p in procs) p.Dispose(); }
                await Task.Delay(1000, ct).ConfigureAwait(false);
            }
            return IsClaudeRunning()
                ? (true, Loc.T("u.running"))
                : (false, Loc.T("u.timeout"));
        }
        catch (OperationCanceledException) { return (false, Loc.T("u.cancel")); }
        catch (Exception ex) { return (false, ex.Message); }
        finally
        {
            if (held) { try { gate!.Release(); } catch { } }
            gate?.Dispose();
        }
    }
}
