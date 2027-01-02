using Avalonia.Threading;
using TaskKillr.Core.Diagnostics;

namespace TaskKillr.App.Services;

/// <summary>
/// Writes every error nothing caught to the log. One on the UI thread is shown too, and the app goes on.
/// </summary>
public sealed class CrashHooks : IDisposable
{
    private readonly DiagLog _log;
    private readonly Action<Exception> _show;

    public CrashHooks(DiagLog log, Action<Exception> show)
    {
        _log = log;
        _show = show;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomain;
        TaskScheduler.UnobservedTaskException += OnTask;
        Dispatcher.UIThread.UnhandledException += OnUiThread;
    }

    private void OnAppDomain(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception error)
            _log.Crashed("app", error);
    }

    private void OnTask(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _log.Crashed("background task", e.Exception);
        e.SetObserved();
    }

    private void OnUiThread(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log.Crashed("UI thread", e.Exception);
        e.Handled = true;
        _show(e.Exception);
    }

    public void Dispose()
    {
        AppDomain.CurrentDomain.UnhandledException -= OnAppDomain;
        TaskScheduler.UnobservedTaskException -= OnTask;
        Dispatcher.UIThread.UnhandledException -= OnUiThread;
    }
}
