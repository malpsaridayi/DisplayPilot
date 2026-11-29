using DisplayPilot.Core;
using System.Threading;
using System.Windows;

namespace DisplayPilot.App;

public partial class App : System.Windows.Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private bool _ownsMutex;
    private volatile bool _exiting;

    /// <summary>Uygulama Windows oturumu açılırken (--startup) başlatıldıysa true.</summary>
    internal static bool LaunchedAtLogin { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _mutex = new Mutex(true, @"Local\DisplayPilot.App.SingleInstance", out _ownsMutex);
        if (!_ownsMutex)
        {
            // Oturum açılışında ikinci kez tetiklenirse (görev + eski kısayol) var olan pencereyi açmaz.
            if (e.Args.Contains("--startup", StringComparer.OrdinalIgnoreCase)) { Shutdown(); return; }
            try
            {
                using var signal = EventWaitHandle.OpenExisting(@"Local\DisplayPilot.App.Show");
                signal.Set();
            }
            catch (WaitHandleCannotBeOpenedException) { }
            Shutdown();
            return;
        }
        DispatcherUnhandledException += (_, args) =>
            LocalEventLog.Write("unhandled-ui-error", args.Exception.GetType().Name + ": " + args.Exception.Message);
        TaskScheduler.UnobservedTaskException += (_, args) =>
            LocalEventLog.Write("unobserved-task-error", args.Exception.GetType().Name + ": " + args.Exception.Message);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LocalEventLog.Write("fatal-error", args.ExceptionObject is Exception ex
                ? ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace
                : "Unhandled non-exception error.");
        LocalEventLog.PruneOld();
        LocalEventLog.Write("start", "DisplayPilot started in the current user session.");
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset,
            @"Local\DisplayPilot.App.Show");
        // DISPLAYPILOT_LANG / DISPLAYPILOT_THEME kayıtlı dili ve temayı geçici olarak geçersiz kılar; test ve destek için.
        UiSettings startup;
        try { startup = new UiSettingsStore().Load(); } catch (Exception) { startup = new UiSettings(); }
        string? forced = Environment.GetEnvironmentVariable("DISPLAYPILOT_LANG");
        Loc.SetSilently(Loc.Detect(Loc.IsSupported(forced) ? forced : startup.Language));
        ThemeManager.Apply(ThemeManager.Parse(Environment.GetEnvironmentVariable("DISPLAYPILOT_THEME") ?? startup.Theme),
            Environment.GetEnvironmentVariable("DISPLAYPILOT_PALETTE") ?? startup.Palette ?? "mint");
        ThemeManager.WatchSystem();
        LaunchedAtLogin = e.Args.Contains("--startup", StringComparer.OrdinalIgnoreCase);
        var window = new MainWindow();
        MainWindow = window;
        if (LaunchedAtLogin)
        {
            // Windows ile başlarken arka planda (tepside) açılır: pencere hiç görünmez, yalnızca tepsi simgesi belirir.
            window.Opacity = 0;
            window.ShowInTaskbar = false;
            window.Show();
            window.Hide();
            window.Opacity = 1;
            window.ShowInTaskbar = true;
        }
        else window.Show();
        _ = Task.Run(() =>
        {
            while (!_exiting)
            {
                try
                {
                    if (_showEvent.WaitOne(250) && !_exiting)
                        Dispatcher.BeginInvoke(() => window.Open());
                }
                catch (ObjectDisposedException) { break; }
            }
        });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        LocalEventLog.Write("exit", "DisplayPilot exited.");
        _exiting = true;
        _showEvent?.Set();
        _showEvent?.Dispose();
        if (_ownsMutex) _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
