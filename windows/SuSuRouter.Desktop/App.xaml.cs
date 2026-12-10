using System.Windows;
using System.Windows.Threading;

namespace SuSuRouter.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        DiagnosticsLogger.Info("application_start", "SuSu Router desktop process starting.");
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        DiagnosticsLogger.Info("application_exit", $"Application exit code: {e.ApplicationExitCode}.");
        base.OnExit(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        DiagnosticsLogger.Error("dispatcher_unhandled_exception", "Unhandled UI-thread exception.", e.Exception);
        // Keep WPF's default fail-fast behavior; logging must not hide an unstable process.
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        DiagnosticsLogger.Error("appdomain_unhandled_exception",
            $"Unhandled exception. IsTerminating={e.IsTerminating}.", e.ExceptionObject as Exception);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        DiagnosticsLogger.Error("unobserved_task_exception", "An unobserved background task exception occurred.", e.Exception);
        e.SetObserved();
    }
}
