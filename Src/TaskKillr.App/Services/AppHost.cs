using System.Reflection;
using TaskKillr.Core.Diagnostics;
using TaskKillr.Core.Processes;
using TaskKillr.Core.Runners;
using TaskKillr.Core.Settings;
using TaskKillr.Core.Updates;
using TaskKillr.Platform;

namespace TaskKillr.App.Services;

/// <summary>What the app runs on, wired once. Tests build one on fakes.</summary>
public sealed class AppHost : IDisposable
{
    private readonly ISettingsStore _store;
    private readonly IDiagSink _sink;

    public AppHost(IProcessSource source, IProcessKiller killer, IHeldFilesReader files, IGameFinder games, IProjectFinder projects, ISettingsStore store, IGitHub gitHub,
        IDiagSink sink, IUpdater updater, TimeProvider time, bool devCopy, string? logsFolder = null)
    {
        _store = store;
        _sink = sink;
        Settings = store.Load();
        Source = source;
        Files = files;
        GitHub = gitHub;
        Time = time;
        DevCopy = devCopy;
        LogsFolder = logsFolder;
        Log = new DiagLog(sink, new LogRedactor());
        Updates = new UpdateService(updater, time, Log);
        Tracker = new ProcessTracker(games, projects, Environment.ProcessorCount, Environment.ProcessId);
        Killer = new KillService(source, killer, Environment.ProcessId);
    }

    public static string Version { get; } =
        typeof(AppHost).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    public AppSettings Settings { get; private set; }
    public IProcessSource Source { get; }
    public ProcessTracker Tracker { get; }
    public KillService Killer { get; }
    public IHeldFilesReader Files { get; }
    public IGitHub GitHub { get; }
    public DiagLog Log { get; }
    public UpdateService Updates { get; }
    public TimeProvider Time { get; }
    public bool DevCopy { get; }
    public string? LogsFolder { get; }

    public static AppHost CreateReal(bool dev)
    {
        AppPaths paths = AppPaths.ForCurrentUser(dev);
        return new AppHost(new ProcessReader(), new ProcessKiller(), new HeldFilesReader(), new GameFinder(), new ProjectFinder(), new SettingsStore(paths.Settings), new GhCli(),
            new FileDiagSink(paths.Logs), new VelopackUpdater(), TimeProvider.System, dev, paths.Logs);
    }

    /// <summary>Changes the settings and saves them, if anything changed.</summary>
    public void UpdateSettings(Func<AppSettings, AppSettings> change)
    {
        AppSettings next = change(Settings);
        if (next == Settings)
            return;
        Settings = next;
        if (!_store.Save(next))
            Log.SettingsSaveFailed();
    }

    public void Start()
    {
        Log.AppStarted(Version, DevCopy);
        Updates.Start();
    }

    public void Dispose()
    {
        Updates.OnQuit();
        Updates.Dispose();
        Log.AppStopped();
        // The reader isn't disposed: a last reading may still be running, and the process is ending anyway.
        (_sink as IDisposable)?.Dispose();
    }
}
