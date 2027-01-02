using TaskKillr.Core.Processes;

namespace TaskKillr.Core.Tests;

public sealed class ProcessTrackerTests
{
    private const int Own = 9999;
    private static readonly FakeProjects Folders = new();
    private readonly ProcessTracker _tracker = new(new NoGames(), Folders, processors: 4, ownId: Own);

    private Dictionary<int, TrackedProcess> Track(params ProcessRecord[] processes) =>
        _tracker.Track(processes, TrackerOptions.Default, 0).ToDictionary(t => t.Process.Id);

    [Fact]
    public void WhatAnEditorStartsGoesOnItsPageHoweverDeep()
    {
        Dictionary<int, TrackedProcess> found = Track(
            Make.Process(1, "UnrealEditor.exe", line: "UnrealEditor.exe Starfall.uproject"),
            Make.Process(2, "cmd.exe", parent: 1, started: 1),
            Make.Process(3, "dotnet.exe", parent: 2, line: "dotnet.exe some.dll", started: 2),
            Make.Process(4, "python.exe", parent: 3, started: 3));
        found.Values.Should().OnlyContain(t => t.Engine == Engine.Unreal && t.Project == "Starfall" && !t.Orphaned).And.HaveCount(4);
        found[3].StartedBy.Should().Be("cmd.exe (2)");
    }

    [Fact]
    public void AnOrphanSeenForTheFirstTimeIsNamedByWhereItWasLaunched() =>
        Track(Make.Process(FakeProjects.LaunchedFromBurrow, "ShaderCompileWorker.exe", parent: 1))[FakeProjects.LaunchedFromBurrow]
            .Project.Should().Be("burrow-repo");

    [Fact]
    public void AProjectOnTheCommandLineGoesByItsRepositoryAndBeatsTheLaunchFolder() =>
        Track(Make.Process(FakeProjects.LaunchedFromBurrow, "Unity.exe", line: @"Unity.exe -projectPath E:\work\starfall-repo\Client"))
            [FakeProjects.LaunchedFromBurrow].Project.Should().Be("starfall-repo");

    [Fact]
    public void ARunnersJobIsNamedByItsRepositoryThoughNothingElseCanBeRead()
    {
        TrackedProcess unity = Track(
            Make.Process(1, "Runner.Listener.exe"), Make.Process(2, "Runner.Worker.exe", parent: 1, started: 1),
            Make.Process(3, "pwsh.exe", parent: 2, started: 2), Make.Process(4, "Unity.exe", parent: 3, started: 3)).Values.Single();
        (unity.Project, unity.StartedBy).Should().Be(("job-repo", "pwsh.exe (3), in a GitHub Actions job"));
    }

    [Fact]
    public void AvaloniasBuildTelemetryIsNoOrphan()
    {
        TrackedProcess found = Track(Make.Process(1, "dotnet.exe", parent: 50,
            line: @"""C:\dotnet\dotnet.exe"" exec --runtimeconfig ""C:\packages\runtimeconfig.json"" ""C:\packages\Avalonia.BuildServices.Collector.dll""")).Values.Single();
        (found.Orphaned, found.Identity.What).Should().Be((false, "Avalonia build telemetry"));
    }

    [Fact]
    public void ASharedToolNothingClaimsIsGlobal() =>
        Track(Make.Process(1, "pwsh.exe"), Make.Process(2, "adb.exe", parent: 1)).Should().ContainSingle()
            .Which.Value.Engine.Should().Be(Engine.Global);

    [Fact]
    public void DotNetHasItsOwnPageUnlessAnEngineStartedIt()
    {
        Dictionary<int, TrackedProcess> found = Track(
            Make.Process(1, "pwsh.exe"),
            Make.Process(2, "dotnet.exe", parent: 1, line: @"""C:\Program Files\dotnet\dotnet.exe"" watch run", started: 1),
            Make.Process(3, "MyApp.exe", parent: 2, started: 2),
            Make.Process(4, "VBCSCompiler.exe", parent: 60),
            Make.Process(5, "Unity.exe"),
            Make.Process(6, "dotnet.exe", parent: 5, line: @"dotnet exec ""C:\tools\Some Server.dll""", started: 1));
        found.ToDictionary(f => f.Key, f => (f.Value.Engine, f.Value.Identity.What)).Should().BeEquivalentTo(new Dictionary<int, (Engine, string)>
        {
            [2] = (Engine.DotNet, "dotnet watch"), [3] = (Engine.DotNet, "Helper"), [4] = (Engine.DotNet, "Build server"),
            [5] = (Engine.Unity, "Editor"), [6] = (Engine.Unity, "Some Server.dll"),
        });
    }

    [Fact]
    public void AnAppRunFromItsRepositoryIsListedAndCanBeOrphaned()
    {
        ProcessTracker tracker = new ProcessTracker(new EverythingIsDotNet(), Folders, 1, Own);
        TrackedProcess app = tracker.Track([Make.Process(1, "MyApp.exe", parent: 50, path: @"E:\work\app\bin\MyApp.exe")], TrackerOptions.Default, 0).Single();
        (app.Engine, app.Identity.What, app.Orphaned).Should().Be((Engine.DotNet, "App", true));
    }

    [Fact]
    public void WindowsCrashReporterGoesWithWhatCrashed() =>
        Track(Make.Process(1, "dotnet.exe", line: "dotnet test"), Make.Process(2, "svchost.exe"), Make.Process(3, "WerFault.exe", parent: 2, line: "WerFault.exe -u -p 1 -s 460", started: 5))[3]
            .Identity.Should().Be(new Identity(Engine.DotNet, ProcessRole.Worker, "Crash report"));

    [Fact]
    public void NoCopyOfThisAppIsListed() =>
        Track(Make.Process(1, "dotnet.exe", line: "dotnet run"), Make.Process(2, "TaskKillr.exe", parent: 1, started: 1)).Keys.Should().Equal(1);

    private sealed class EverythingIsDotNet : IGameFinder
    {
        public Engine? EngineOf(string programPath, IReadOnlyList<string> projectFolders) => Engine.DotNet;
    }

    [Fact]
    public void AWorkerIsOrphanedOnceWhatStartedItEndsAndStillSaysWhoThatWas()
    {
        ProcessRecord editor = Make.Process(1, "UnrealEditor.exe", line: "UnrealEditor.exe Starfall.uproject");
        ProcessRecord tool = Make.Process(2, "python.exe", parent: 1, started: 1);
        Track(editor, tool)[2].Orphaned.Should().BeFalse();

        TrackedProcess after = Track(tool)[2];
        (after.Engine, after.Orphaned, after.Project).Should().Be((Engine.Unreal, true, "Starfall"));
        after.StartedBy.Should().Be("UnrealEditor.exe (1), which has ended");
    }

    [Fact]
    public void AReusedParentIdDoesNotHideAnOrphan() =>
        Track(Make.Process(2, "ShaderCompileWorker.exe", parent: 1, started: 5), Make.Process(1, "notepad.exe", started: 60))[2].Orphaned
            .Should().BeTrue("that notepad started after the worker, so it isn't its parent");

    [Fact]
    public void ACrashReporterIsJudgedByWhatItWatches()
    {
        // Started through a go-between, so its parent is always gone.
        ProcessRecord reporter = Make.Process(3, "CrashReportClientEditor.exe", parent: 77, line: "CrashReportClientEditor.exe -READ=6 -MONITOR=1 -unattended", started: 1);
        Track(Make.Process(1, "UnrealEditor.exe"), reporter)[3].Orphaned.Should().BeFalse();
        Track(reporter)[3].Orphaned.Should().BeTrue();
    }

    [Theory]
    [InlineData("zenserver.exe", null)]
    [InlineData("VBCSCompiler.exe", null)]
    [InlineData("dotnet.exe", "dotnet MSBuild.dll /nodemode:1 /nodeReuse:true")]
    [InlineData("UnrealEditor.exe", "UnrealEditor.exe Starfall.uproject")]
    public void ServicesAndOpenEditorsAreNeverOrphans(string name, string? line) =>
        Track(Make.Process(2, name, parent: 1, line: line))[2].Orphaned.Should().BeFalse();

    [Fact]
    public void AnAbandonedCommandletIsAnOrphan() =>
        Track(Make.Process(2, "UnrealEditor-Cmd.exe", parent: 1, line: "UnrealEditor-Cmd.exe Starfall.uproject -run=Cook"))[2].Orphaned.Should().BeTrue();

    [Fact]
    public void ProgramsWithALifeOfTheirOwnPlumbingAndThisAppAreNotListed() =>
        Track(
            Make.Process(1, "Unity.exe"),
            Make.Process(2, "rider64.exe", parent: 1, started: 1),
            Make.Process(3, "conhost.exe", parent: 1, started: 1),
            Make.Process(Own, "TaskKillr.exe", parent: 1, started: 1)).Keys.Should().Equal(1);

    [Fact]
    public void GamesCanBeHidden() =>
        _tracker.Track([Make.Process(1, "UnrealEditor.exe", line: "UnrealEditor.exe A.uproject -game")], TrackerOptions.Default with { ShowGames = false }, 0)
            .Should().BeEmpty();

    [Fact]
    public void ExtraProgramsJoinTheGlobalPage() =>
        _tracker.Track([Make.Process(1, "node.exe")], TrackerOptions.Default with { ExtraPrograms = ["Node"] }, 0)
            .Should().ContainSingle().Which.Engine.Should().Be(Engine.Global);

    [Fact]
    public void ProcessorUseIsMeasuredBetweenReadingsAcrossAllProcessors()
    {
        ProcessRecord worker = Make.Process(1, "ShaderCompileWorker.exe");
        _tracker.Track([worker], TrackerOptions.Default, 0)[0].CpuPercent.Should().Be(0);
        _tracker.Track([worker with { CpuTime = TimeSpan.FromSeconds(4) }], TrackerOptions.Default, TimeSpan.FromSeconds(2).Ticks)[0]
            .CpuPercent.Should().BeApproximately(50, 0.01, "4 seconds of work in 2, on 4 processors");
    }
}
