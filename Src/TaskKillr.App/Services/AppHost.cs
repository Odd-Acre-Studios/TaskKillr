using System.Reflection;
using TaskKillr.Core;
using TaskKillr.Core.Diagnostics;
using TaskKillr.Core.Processes;
using TaskKillr.Core.Runners;
using TaskKillr.Core.Settings;
using TaskKillr.Core.Updates;
using TaskKillr.Core.Windows;
using TaskKillr.Platform;

namespace TaskKillr.App.Services;

/// <summary>The processes on this PC, and what can be asked about them.</summary>
public sealed record Machine(IProcessSource Source, IProcessKiller Killer, IHeldFilesReader Files, IGameFinder Games, IProjectFinder Projects);

/// <summary>The outside world, as the app sees it. Tests swap these.</summary>
/// <param name="Pc">This PC's name.</param>
public sealed record AppParts(Machine Machine, IGitHub GitHub, ISettingsFile Settings, IDiagSink Log, IUpdater Updater, IShellOpen Shell, TimeProvider Time, string Pc = "");

/// <summary>What the app runs on, wired by hand in one place.</summary>
public sealed class AppHost : IWindowMemory, IDisposable
{
    public const string Name = "TaskKillr";

    private readonly IDiagSink _sink;
    private readonly string _pc;

    public AppHost(Copy copy, AppPaths? paths, AppParts parts)
    {
        Copy = copy;
        Paths = paths;
        Shell = parts.Shell;
        Time = parts.Time;
        _pc = parts.Pc;
        GitHub = parts.GitHub;
        Source = parts.Machine.Source;
        Files = parts.Machine.Files;
        _sink = parts.Log;
        Log = new DiagLog(parts.Log);
        Log.AppStarted(Version, copy.ToString().ToLowerInvariant());
        Settings = new SettingsKeeper<AppSettings>(parts.Settings, parts.Time);
        if (Settings.Problem is { } problem)
            Log.SettingsUnreadable(problem.Reason, problem.KeptAs);
        Settings.SaveFailed += Log.SettingsNotSaved;
        Updates = new UpdateService(parts.Updater, parts.Time, Log);
        Tracker = new ProcessTracker(parts.Machine.Games, parts.Machine.Projects, Environment.ProcessorCount, Environment.ProcessId);
        Killer = new KillService(parts.Machine.Source, parts.Machine.Killer, Environment.ProcessId);
    }

    public static string Version { get; } =
        typeof(AppHost).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>The app's GitHub page. The release job in ci.yml stamps it in; a local build has none, and doesn't update.</summary>
    public static string RepositoryUrl { get; } =
        typeof(AppHost).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(data => data.Key == "AppRepositoryUrl").Value ?? "";

    public Copy Copy { get; }
    public AppPaths? Paths { get; }
    public IShellOpen Shell { get; }
    public TimeProvider Time { get; }
    public DiagLog Log { get; }
    public SettingsKeeper<AppSettings> Settings { get; }
    public UpdateService Updates { get; }
    public IProcessSource Source { get; }
    public ProcessTracker Tracker { get; }
    public KillService Killer { get; }
    public IHeldFilesReader Files { get; }
    public IGitHub GitHub { get; }

    public string Title => Copy == Copy.Dev ? Name + " (dev)" : Name;

    /// <summary>A portable copy moves between PCs, so it remembers each. Up to 0.2.1 it had one place for all of them.</summary>
    WindowPlacement? IWindowMemory.Window
    {
        get => (Copy == Copy.Portable ? PcWindows.On(Settings.Current.WindowOnPcs, _pc) : null) ?? Settings.Current.Window;
        set => Settings.Change(settings => Copy == Copy.Portable && value is not null
            ? settings with { WindowOnPcs = PcWindows.With(settings.WindowOnPcs, _pc, value) }
            : settings with { Window = value });
    }

    /// <summary>The user's app, with its data in the given folders.</summary>
    public static AppHost CreateReal(Copy copy, AppPaths paths, IUpdater updater) => new(copy, paths, new AppParts(
        new Machine(new ProcessReader(), new ProcessKiller(), new HeldFilesReader(), new GameFinder(), new ProjectFinder()),
        new GhCli(),
        new SettingsFile(paths.Settings, TimeProvider.System),
        new LogFile(Path.Combine(paths.Logs, Name.ToLowerInvariant() + ".log"), TimeProvider.System),
        updater, new ShellOpen(), TimeProvider.System, Environment.MachineName));

    /// <summary>Saves what is left, then lets a downloaded update install.</summary>
    public void Dispose()
    {
        Settings.Dispose();
        Updates.OnQuit();
        Updates.Dispose();
        Log.AppStopped();
        // The process reader isn't disposed: a last reading may still be running, and the program is ending anyway.
        (_sink as IDisposable)?.Dispose();
    }
}
