using Avalonia.Controls;
using Avalonia.Threading;
using TaskKillr.App.ViewModels;
using TaskKillr.App.Views;

namespace TaskKillr.App.Services;

/// <summary>The app from its first window to its last save. Closing the window ends it.</summary>
public sealed class RunningApp : IDisposable
{
    private readonly AppHost _host;
    private readonly CrashHooks _crashes;
    private readonly CancellationTokenSource _stop = new();

    public RunningApp(AppHost host)
    {
        _host = host;
        Model = new MainWindowViewModel(host);
        _crashes = new CrashHooks(host.Log, error => Model.Warn($"Something went wrong: {error.Message} The app goes on, and the log has the details."));
        Window = new MainWindow { DataContext = Model, Host = host };

        host.Settings.SaveFailed += error => Dispatcher.UIThread.Post(() => Model.Warn($"Your settings couldn't be saved: {error.Message}"));
        if (host.Settings.Problem is { } problem)
            Model.Warn("Your settings couldn't be read, so the app started with the standard ones. " + (problem.KeptAs is null
                ? "The old file is in use by something else, so changes are not saved this time."
                : $"The old file is kept as {problem.KeptAs}."));
        host.Updates.QuitRequested += Window.Close;
        Window.Opened += (_, _) => host.Updates.Start();
        Window.Activated += (_, _) => Model.LookedAt();
        Window.PropertyChanged += (_, change) =>
        {
            if (change.Property == Avalonia.Controls.Window.WindowStateProperty && IsOnScreen)
                Model.LookedAt();
        };
    }

    public MainWindow Window { get; }
    public MainWindowViewModel Model { get; }

    private bool IsOnScreen => Window.WindowState != WindowState.Minimized;

    /// <summary>Reads the processes and GitHub at their pace, whenever someone can see the result, until the app ends.</summary>
    public void StartReading()
    {
        _ = Model.RunAsync(() => IsOnScreen, _stop.Token);
        _ = Model.Runners.RunAsync(() => IsOnScreen, _stop.Token);
    }

    /// <summary>Lets another launch of the app bring this window to the front.</summary>
    public void Listen(Platform.SingleInstance instance) => _ = instance.ListenAsync(() => Dispatcher.UIThread.Post(Show), _stop.Token);

    /// <summary>Brings the window to the front, from the taskbar too.</summary>
    public void Show()
    {
        Window.Show();
        if (Window.WindowState == WindowState.Minimized)
            Window.WindowState = WindowState.Normal;
        Window.Activate();
    }

    public void Dispose()
    {
        _stop.Cancel();
        Model.Runners.CancelSignIn();
        _host.Dispose();
        _crashes.Dispose();
    }
}
