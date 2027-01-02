using TaskKillr.App.Services;
using TaskKillr.Core;
using TaskKillr.Core.Diagnostics;
using TaskKillr.Core.Settings;
using TaskKillr.Core.Updates;
using TaskKillr.Platform;

namespace TaskKillr.App.Screens;

/// <summary>A PC and a GitHub that are only lists, and the app put together on them: for the demo, the pictures and the tests.</summary>
internal sealed class PretendWorld(PretendMachine? machine = null, PretendGitHub? gitHub = null)
{
    public PretendMachine Machine { get; } = machine ?? BusyMachine.Create(StoppedClock.Moment);

    public PretendGitHub GitHub { get; } = gitHub ?? new PretendGitHub();

    private Machine AsMachine => new(Machine, Machine, Machine, new NoGames(), Machine);

    public AppHost CreateHost(StageSetup setup, Stage stage, TimeProvider time) =>
        new(setup.Copy, setup.Copy == Copy.Demo ? null : new AppPaths(@"C:\Nowhere"), new AppParts(AsMachine, GitHub, stage.SettingsFile, stage.Log, stage.Updater,
            stage.Shell, time, setup.Copy == Copy.Installed ? stage.AutoStart : null, setup.Pc));

    /// <summary>What <c>--demo</c> runs on. Nothing in it is real, so nothing can be killed or canceled by mistake.</summary>
    public static AppHost CreateDemo()
    {
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        PretendWorld world = new(BusyMachine.Create(now), new PretendGitHub(now));
        MemorySettingsFile settings = new("""{ "version": 1, "openPage": "Unreal" }""");
        return new AppHost(Copy.Demo, null, new AppParts(world.AsMachine, world.GitHub, settings, new NoDiagSink(), new NoUpdater(), new ShellOpen(), TimeProvider.System));
    }
}
