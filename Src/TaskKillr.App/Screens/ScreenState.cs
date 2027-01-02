using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using TaskKillr.App.Services;
using TaskKillr.App.ViewModels;
using TaskKillr.Core;
using TaskKillr.Core.Processes;
using TaskKillr.Core.Runners;

namespace TaskKillr.App.Screens;

/// <summary>One screen in one state, to draw and look at.</summary>
/// <param name="Name">Also the picture's file name.</param>
internal sealed record ScreenState(string Name, StageSetup Setup, Action<Stage>? Arrange = null)
{
    private const string LongName = "AVeryLongProgramNameThatSomebodyReallyGaveToTheirOwnToolBecauseNobodyStoppedThem.exe";

    private static readonly StageSetup Usual = new(Settings: On("Unreal"));
    private static readonly StageSetup Smallest = Usual with { Width = 900, Height = 560 };
    private static readonly StageSetup Wide = Usual with { Width = 2560, Height = 1080 };

    /// <summary>Only for an app that has the switch.</summary>
    private static ScreenState[] StartWithWindows =>
    [
        new("settings-starts-with-windows", Usual, stage =>
        {
            stage.AutoStart.Turn(true);
            OpenThisApp(stage);
        }),
        new("settings-start-blocked", Usual, stage =>
        {
            stage.AutoStart.Turn(true);
            stage.AutoStart.IsBlockedByWindows = true;
            OpenThisApp(stage);
        }),
    ];

    /// <summary>Every screen in every state it can be in. A new screen or state is added here; the tests then check it too.</summary>
    public static IReadOnlyList<ScreenState> All { get; } =
    [
        // Processes
        new("list-first-run", With(() => new PretendMachine(), () => new PretendGitHub { Problem = GitHubProblem.NotInstalled }) with { Settings = null }, Read),
        new("list-before-the-first-reading", Usual),
        new("list-typical", Usual, Read),
        new("list-one", Usual with { Settings = On("Unity") }, Read),
        new("list-picked", Usual, PickOrphan),
        new("list-pointed-at", Usual, stage =>
        {
            Read(stage);
            PointAt(stage, stage.Named<ListBox>("List").ContainerFromIndex(2)!);
        }),
        new("list-filtered", Usual, stage =>
        {
            Read(stage);
            Page(stage).FilterCommand.Execute(Page(stage).Filters.Single(filter => filter.Label == "starfall"));
        }),
        new("list-filtered-to-nothing", Usual, stage =>
        {
            Read(stage);
            Page(stage).FilterCommand.Execute(Page(stage).Filters.Single(filter => filter.Label == "burrow"));
            stage.World.Machine.End(13);
            Read(stage);
        }),
        new("list-most-processes", With(() => Crowd(300)), Read),
        new("list-long-names", With(LongNames), stage =>
        {
            Read(stage);
            Page(stage).Selected = Page(stage).Rows[0];
        }),
        new("list-killed", Usual, stage =>
        {
            Read(stage);
            Kill(stage);
        }),
        new("list-not-killed", Usual, stage =>
        {
            Read(stage);
            stage.World.Machine.IsStubborn = true;
            Kill(stage);
        }),
        new("list-demo", new StageSetup(Copy.Demo, Settings: On("Unreal")), Read),

        // GitHub runners
        new("runners-reading", With(null, () => new PretendGitHub { IsSilent = true }), ReadProcesses),
        new("runners-not-installed", With(null, () => new PretendGitHub { Problem = GitHubProblem.NotInstalled }), Read),
        new("runners-signed-out", With(null, () => new PretendGitHub { Problem = GitHubProblem.SignedOut }), Read),
        new("runners-needs-permission", With(null, () => new PretendGitHub { Problem = GitHubProblem.NeedsPermission }), Read),
        new("runners-code", With(null, () => new PretendGitHub { Problem = GitHubProblem.SignedOut }), ShowCode),
        new("runners-none", With(null, () => new PretendGitHub { HasRunners = false }), stage =>
        {
            stage.World.GitHub.Runs.Clear();
            Read(stage);
        }),
        new("runners-offline-at-start", With(null, () => new PretendGitHub { Problem = GitHubProblem.Unreachable }), Read),
        new("runners-offline-later", Usual, stage =>
        {
            Read(stage);
            stage.World.GitHub.Problem = GitHubProblem.Unreachable;
            Read(stage);
        }),
        new("runners-long-names", Usual, stage =>
        {
            stage.World.GitHub.Change(4, run => run with { Workflow = "Nightly build of everything for every platform", Runner = "bravo+alpha+charlie+delta-build-machine+echo-build-machine" });
            Read(stage);
        }),
        new("runners-closed", Usual, stage =>
        {
            Read(stage);
            stage.Model.Runners.ToggleCommand.Execute(null);
        }),
        new("runners-turned-off", Usual, stage =>
        {
            stage.Model.Settings.ShowRunners = false;
            Read(stage);
        }),

        // Messages
        new("message-several-long", Smallest, stage =>
        {
            Read(stage);
            stage.Model.Messages.Error($"Couldn't kill {LongName} (4120): the process is still there. A driver can hold one up for a while, and it ends by itself once that lets go.");
            stage.Model.Messages.Warning("Your settings couldn't be read, so the app started with the standard ones. The old file is in use by something else, so changes are not saved this time.");
            stage.Model.Messages.Success("Killed UnrealEditor.exe (10) and 2 it started.");
        }),
        new("message-app-error", Usual, stage =>
        {
            Read(stage);
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("The list could not be sorted."));
        }),
        new("message-settings-unreadable", Usual with { Settings = "{ broken" }, Read),
        new("message-settings-locked", Usual with { Settings = "{ broken", SettingsLocked = true }, Read),
        new("message-settings-not-saved", Usual, stage =>
        {
            Read(stage);
            stage.SettingsFile.WriteFailure = new IOException("There is not enough space on the disk.");
            stage.Model.Settings.ShowGames = false;
            stage.Host.Settings.Flush();
        }),

        // Settings
        new("settings-installed", Usual, OpenSettings),
        new("settings-filled-in", Usual, stage =>
        {
            stage.Model.Settings.ProjectFolders = "E:\\Builds\nD:\\Exported games\\Starfall";
            stage.Model.Settings.ExtraPrograms = "node, python, java";
            OpenSettings(stage);
        }),
        new("settings-this-app-portable", Usual with { Copy = Copy.Portable }, OpenThisApp),
        new("settings-this-app-dev", Usual with { Copy = Copy.Dev }, OpenThisApp),
        new("settings-this-app-demo", Usual with { Copy = Copy.Demo }, OpenThisApp),
        new("settings-refresh-open", Usual, stage =>
        {
            OpenSettings(stage);
            stage.Named<ComboBox>("Refresh").IsDropDownOpen = true;
        }),
        new("settings-tooltip", Usual, stage =>
        {
            OpenThisApp(stage);
            Button button = stage.Named<Button>("OpenLogs");
            PointAt(stage, button);
            ToolTip.SetIsOpen(button, true);
            stage.WaitForFades();
        }),
        .. AppHost.OffersStartWithWindows ? StartWithWindows : [],

        // Updates
        new("update-checking", Usual, stage =>
        {
            stage.Updater.Check = new TaskCompletionSource<string?>();
            CheckForUpdates(stage);
        }),
        new("update-none", Usual, CheckForUpdates),
        new("update-offline", Usual, stage =>
        {
            stage.Updater.Check = new TaskCompletionSource<string?>();
            stage.Updater.Check.SetException(new HttpRequestException("No such host is known."));
            CheckForUpdates(stage);
        }),
        new("update-downloading", Usual, stage =>
        {
            stage.Updater.Download = new TaskCompletionSource();
            FindUpdate(stage);
        }),
        new("update-ready", Usual, FindUpdate),

        // Sizes
        new("smallest-list", Smallest, Read),
        new("smallest-picked", Smallest, PickOrphan),
        new("smallest-long-names", With(LongNames) with { Width = 900, Height = 560 }, Read),
        new("smallest-needs-permission", With(null, () => new PretendGitHub { Problem = GitHubProblem.NeedsPermission }) with { Width = 900, Height = 560 }, Read),
        new("smallest-code", With(null, () => new PretendGitHub { Problem = GitHubProblem.SignedOut }) with { Width = 900, Height = 560 }, ShowCode),
        new("smallest-settings", Smallest, OpenSettings),
        new("smallest-this-app", Smallest, FindUpdate),
        new("wide-list", Wide, PickOrphan),
        new("wide-settings", Wide, OpenSettings),
        new("scale-150-list", Usual with { Scaling = 1.5 }, Read),
        new("scale-150-settings", Usual with { Scaling = 1.5 }, OpenSettings),
        new("scale-200-list", Usual with { Scaling = 2 }, Read),
        new("scale-200-settings", Usual with { Scaling = 2 }, OpenSettings),
    ];

    private static string On(string page) => JsonSerializer.Serialize(new { version = 1, openPage = page });

    /// <summary>A stage has its own copy of the lists, since a state can change them.</summary>
    private static StageSetup With(Func<PretendMachine>? machine, Func<PretendGitHub>? gitHub = null) =>
        Usual with { World = () => new PretendWorld(machine?.Invoke(), gitHub?.Invoke()) };

    private static ProcessPageViewModel Page(Stage stage) => (ProcessPageViewModel)stage.Model.Page;

    /// <summary>A build server at its busiest.</summary>
    private static PretendMachine Crowd(int count)
    {
        PretendMachine machine = BusyMachine.Create(PretendMachine.Now);
        for (int i = 0; i < count; i++)
            machine.Add(1000 + i, "ShaderCompileWorker.exe", 10, null, i + 1, process => process with { Memory = 212L * 1024 * 1024, Handles = 240, Threads = 9 });
        return machine;
    }

    private static PretendMachine LongNames()
    {
        PretendMachine machine = new();
        machine.Add(4120, "UnrealEditor.exe", 1, $"UnrealEditor.exe \"E:\\Games\\{LongName[..^4]}\\{LongName[..^4]}.uproject\"", 60 * 24 * 400, process => process with
        {
            Memory = 412L * 1024 * 1024 * 1024, GpuMemory = 48L * 1024 * 1024 * 1024, Handles = 1_204_310, Threads = 12_480, Ports = ["1985", "6776/udp", "41000", "41001", "41002/udp"],
        });
        machine.Add(1_204_120, "UnrealEditor-Cmd.exe", 4001, $"UnrealEditor-Cmd.exe \"E:\\Games\\Starfall\\Starfall.uproject\" -run={LongName}", 60 * 30);
        return machine;
    }

    private static void Read(Stage stage)
    {
        ReadProcesses(stage);
        Wait(stage, stage.Model.Runners.ReadAsync());
    }

    private static void ReadProcesses(Stage stage) => Wait(stage, stage.Model.RefreshAsync());

    private static void PickOrphan(Stage stage)
    {
        Read(stage);
        Page(stage).Selected = Page(stage).Rows.Single(row => row.Id == 14);
        Until(stage, () => Page(stage).Files.Count > 0);
    }

    private static void Kill(Stage stage)
    {
        Page(stage).KillCommand.Execute(Page(stage).Rows[0]);
        Until(stage, () => stage.Model.Messages.Shown.Count > 0);
    }

    private static void ShowCode(Stage stage)
    {
        Read(stage);
        stage.Model.Runners.SignInCommand.Execute(null);
        Until(stage, () => stage.Model.Runners.Code is not null);
    }

    private static void OpenSettings(Stage stage)
    {
        Read(stage);
        stage.Model.OpenCommand.Execute(stage.Model.Settings);
        stage.Settle();
    }

    private static void OpenThisApp(Stage stage)
    {
        OpenSettings(stage);
        stage.Named<Border>("ThisApp").BringIntoView();
        stage.Settle();
    }

    private static void CheckForUpdates(Stage stage)
    {
        OpenThisApp(stage);
        stage.Model.Settings.ThisApp.CheckForUpdatesCommand.Execute(null);
    }

    private static void FindUpdate(Stage stage)
    {
        stage.Updater.Offered = "1.4.0";
        CheckForUpdates(stage);
    }

    private static void PointAt(Stage stage, Control control)
    {
        stage.Settle();
        stage.Window.MouseMove(control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), stage.Window)!.Value);
    }

    /// <summary>Reading goes on beside the window, so its result takes a moment.</summary>
    private static void Wait(Stage stage, Task work)
    {
        Until(stage, () => work.IsCompleted);
        work.GetAwaiter().GetResult();
    }

    private static void Until(Stage stage, Func<bool> done)
    {
        for (int i = 0; i < 500 && !done(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        if (!done())
            throw new TimeoutException("It did not happen within five seconds.");
        stage.Settle();
    }
}
