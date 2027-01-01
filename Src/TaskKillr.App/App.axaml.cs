using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using TaskKillr.App.Services;
using TaskKillr.App.ViewModels;
using TaskKillr.App.Views;

namespace TaskKillr.App;

public sealed partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

            AppHost host = AppHost.CreateReal(dev: Program.IsDevCopy);
            // A crash leaves its reason in the log.
            Dispatcher.UIThread.UnhandledException += (_, e) => host.Log.Crashed("UI thread", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception error)
                    host.Log.Crashed("app", error);
            };
            TaskScheduler.UnobservedTaskException += (_, e) => host.Log.Crashed("background task", e.Exception);

            var viewModel = new MainWindowViewModel(host);
            var window = new MainWindow { DataContext = viewModel, Host = host };
            desktop.MainWindow = window;

            // A second launch asks this one to show its window.
            var stop = new CancellationTokenSource();
            _ = Program.Instance?.ListenAsync(() => Dispatcher.UIThread.Post(() => Show(window)), stop.Token);

            window.Opened += (_, _) =>
            {
                host.Start();
                _ = viewModel.RunAsync(() => window.WindowState != WindowState.Minimized, stop.Token);
                _ = viewModel.Runners.RunAsync(() => window.WindowState != WindowState.Minimized, stop.Token);
            };
            window.Activated += (_, _) => viewModel.LookedAt();
            window.PropertyChanged += (_, e) =>
            {
                if (e.Property == Window.WindowStateProperty && window.WindowState != WindowState.Minimized)
                    viewModel.LookedAt();
            };
            desktop.Exit += (_, _) =>
            {
                stop.Cancel();
                viewModel.Runners.CancelSignIn();
                host.Dispose();
            };
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static void Show(Window window)
    {
        window.Show();
        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        window.Activate();
    }
}
