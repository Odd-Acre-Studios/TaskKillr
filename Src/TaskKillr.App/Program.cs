using Avalonia;
using TaskKillr.Platform;
using Velopack;

namespace TaskKillr.App;

internal static class Program
{
    /// <summary>The running instance's guard, listened on by <see cref="App"/>.</summary>
    public static SingleInstance? Instance { get; private set; }

    /// <summary>True for every copy but the installed one: it has its own data folder and runs beside the installed app.</summary>
    public static bool IsDevCopy { get; private set; } = true;

    // Nothing that needs Avalonia or a SynchronizationContext before StartWithClassicDesktopLifetime.
    [STAThread]
    public static void Main(string[] args)
    {
        // First, exactly once: Velopack's install/update/uninstall hooks run here and exit.
        VelopackApp.Build().Run();

        IsDevCopy = !VelopackUpdater.IsRunningInstalled();

        // One at a time (installed and dev each): a second launch shows the running window instead.
        Instance = SingleInstance.ForThisBuild(debug: IsDevCopy);
        if (!Instance.TryAcquire())
        {
            Instance.SignalActivate();
            Instance.Dispose();
            return;
        }

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            Instance?.Dispose();
        }
    }

    // Also used by the visual designer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
#if DEBUG
            .WithDeveloperTools()
#endif
            .LogToTrace();
}
