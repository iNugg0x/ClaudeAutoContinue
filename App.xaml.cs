using System.Windows;
using ClaudeAutoContinue.Services;

namespace ClaudeAutoContinue;

public partial class App : Application
{
    private const string SingleInstanceName = @"Local\ClaudeAutoContinue.SingleInstance";
    private const string ShowEventName = @"Local\ClaudeAutoContinue.ShowWindow";
    private Mutex? _singleInstance;
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _showWait;

    public MainWindow? MainWin { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        // A aplicação só termina quando o utilizador escolhe Sair (menu da bandeja / File > Exit).
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // Tema clássico do WPF (aspeto Windows 9x/2000); se não existir, usa os controlos normais.
        try
        {
            Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/PresentationFramework.Classic;component/themes/classic.xaml", UriKind.Absolute)
            });
        }
        catch { }

        base.OnStartup(e);

        var args = e.Args;
        var minimized = args.Contains(StartupService.MinimizedArg, StringComparer.OrdinalIgnoreCase);

        // Modo auxiliar do arranque do Windows: só garante que o Claude Desktop está em execução e termina.
        if (args.Contains(StartupService.StartClaudeOnlyArg, StringComparer.OrdinalIgnoreCase))
        {
            RunClaudeLauncherOnly();
            return;
        }

        // Instância única: uma segunda execução apenas pede à primeira para mostrar a janela.
        _singleInstance = new Mutex(true, SingleInstanceName, out var createdNew);
        if (!createdNew)
        {
            if (!minimized)
            {
                try { using var ev = EventWaitHandle.OpenExisting(ShowEventName); ev.Set(); } catch { }
            }
            Shutdown();
            return;
        }

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent,
            (_, _) => Dispatcher.InvokeAsync(() => MainWin?.ShowFromTray()), null, Timeout.Infinite, false);

        SessionEnding += (_, _) => MainWin?.PrepareForSessionEnd();

        MainWin = new MainWindow(minimized);
        if (!minimized) MainWin.Show();
    }

    private void RunClaudeLauncherOnly()
    {
        var settings = JsonFile.LoadOrNew<AppSettings>(AppPaths.SettingsPath);
        Task.Run(async () =>
        {
            try { await StartupService.EnsureClaudeRunningAsync(settings.ClaudeAppUserModelId, settings.MinimizeClaudeOnLaunch); }
            catch { }
        }).ContinueWith(_ => Dispatcher.InvokeAsync(() => Shutdown()));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        _showEvent?.Dispose();
        base.OnExit(e);
    }
}
