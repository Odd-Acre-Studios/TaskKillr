using Avalonia;
using TaskKillr.App.Services;
using TaskKillr.Core;
using TaskKillr.Platform;
using Velopack;

namespace TaskKillr.App;

internal static class Program
{
    /// <summary>The running instance's guard, listened on by <see cref="App"/>.</summary>
    public static SingleInstance? Instance { get; private set; }

    /// <summary>Makes what the app runs on, once Avalonia is ready for it.</summary>
    public static Func<AppHost> CreateHost { get; private set; } = () => CreateRealHost(ThisCopy.Find());

    // Nothing that needs Avalonia or a SynchronizationContext before StartWithClassicDesktopLifetime.
    [STAThread]
    public static void Main(string[] args)
    {
        // First, exactly once: Velopack's install/update/uninstall hooks run here and exit.
        // Without auto-apply: with an update waiting, a second launch would install it at once, and Velopack then ends the copy
        // that is open before it can save. Updates install on quit instead.
        VelopackApp.Build().SetAutoApplyOnStartup(false).Run();

        ThisCopy copy = ThisCopy.Find();
        CreateHost = () => CreateRealHost(copy);

        // One at a time (installed and dev each): a second launch shows the running window instead.
        Instance = SingleInstance.ForThisBuild(debug: copy.Kind == Copy.Dev);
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

    private static AppHost CreateRealHost(ThisCopy copy)
    {
        try
        {
            EarlierData.BringAlong(copy.Kind, copy.Paths, AppPaths.ForCurrentUser(dev: false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // It starts with the standard settings. The earlier ones stay where they are.
        }
        return AppHost.CreateReal(copy.Kind, copy.Paths, new VelopackUpdater(AppHost.RepositoryUrl));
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
