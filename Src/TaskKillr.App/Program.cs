using System.Security;
using Avalonia;
using TaskKillr.App.Screens;
using TaskKillr.App.Services;
using TaskKillr.Core;
using TaskKillr.Platform;
using Velopack;

namespace TaskKillr.App;

internal static class Program
{
    /// <summary>Makes what the app runs on, once Avalonia is ready for it.</summary>
    public static Func<AppHost> CreateHost { get; private set; } = PretendWorld.CreateDemo;

    public static ISingleInstance? Instance { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        // First of all: the installer starts the app to let this do its work, and it may end the program here.
        // Without auto-apply: with an update waiting, a second launch would install it at once, and Velopack then ends the copy
        // that is open before it can save. Updates install on quit instead.
        VelopackApp.Build().SetAutoApplyOnStartup(false).OnBeforeUninstallFastCallback(_ => LeaveWindowsClean()).Run();

        int pictures = Array.IndexOf(args, "--screenshot");
        if (pictures >= 0)
            return Screenshots.Run(args.ElementAtOrDefault(pictures + 1));

        // The demo keeps nothing, so it may run beside anything.
        if (args.Contains("--demo"))
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        // One at a time, for each copy with data of its own: a second launch shows the running window instead.
        ThisCopy copy = ThisCopy.Find();
        using SingleInstance instance = new(copy.InstanceName);
        if (!instance.TryBecomeFirst())
        {
            instance.ShowFirst();
            return 0;
        }
        Instance = instance;
        CreateHost = () => CreateRealHost(copy);
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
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
        AutoStart? autoStart = copy.Kind == Copy.Installed && AppHost.OffersStartWithWindows ? new AutoStart(Environment.ProcessPath!) : null;
        AppHost host = AppHost.CreateReal(copy.Kind, copy.Paths, new VelopackUpdater(AppHost.RepositoryUrl), autoStart);
        Try(() => autoStart?.KeepCurrent(), host.Log.StartWithWindowsFailed);
        return host;
    }

    /// <summary>Uninstalling takes the app out of Windows' startup, where it would point at nothing.</summary>
    private static void LeaveWindowsClean() => Try(() => new AutoStart(Environment.ProcessPath!).Forget(), _ => { });

    /// <summary>A company's rules can block the registry. The app runs without it.</summary>
    private static void Try(Action change, Action<Exception> failed)
    {
        try
        {
            change();
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException)
        {
            failed(error);
        }
    }

    /// <summary>Also used by the visual designer.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
