using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using TaskKillr.App.ViewModels;
using TaskKillr.Core.Processes;
using TaskKillr.Core.Runners;
using TaskKillr.Core.Settings;

namespace TaskKillr.App.Tests;

public sealed class RunnersPanelTests
{
    private static UiHarness Open(FakeGitHub? gitHub = null, MemorySettings? settings = null)
    {
        var machine = new FakeMachine();
        machine.Add(10, "UnrealEditor.exe", line: @"UnrealEditor.exe ""E:\Games\Starfall\Starfall.uproject""");
        machine.Add(11, "ShaderCompileWorker.exe", 10);
        var ui = new UiHarness(machine, settings, gitHub);
        ui.ReadGitHub();
        return ui;
    }

    private static Control Row(UiHarness ui, long id) =>
        ui.Named<ListBox>("RunList").GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext is RunRowViewModel run && run.Id == id);

    private static Button Act(UiHarness ui, long id) => Row(ui, id).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("act"));

    private static RunRowViewModel Run(UiHarness ui, long id) => ui.ViewModel.Runners.Runs.Single(r => r.Id == id);

    [Fact]
    public Task ShowsRunnersAndRunsInOrder() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        RunnersPanelViewModel panel = ui.ViewModel.Runners;
        panel.Runners.Select(r => $"{r.Name} {r.Status}: {string.Join(" ", r.Tags)}").Should().Equal(
            "alpha Busy: Windows unreal unity godot", "bravo Idle: Windows unity godot", "charlie Busy: Linux docker a-long-custom-tag another-one");
        panel.Runs.Select(r => $"{r.Status} {r.Project} {string.Join("+", r.Runners)} {r.Time} {r.ButtonText}".Trim()).Should().Equal(
            "Waiting wilderness – 1m Cancel", "Running runes charlie 2m Cancel", "Running starfall alpha 6m Cancel", "Failed burrow bravo+alpha+charlie 11m Re-run",
            "Passed starfall bravo 9m", "Passed emberlight GitHub 14m", "Cancelled burrow alpha 3m Re-run");
        Run(ui, 1).StatusTip.Should().Be("Waiting for a free runner with: unreal");
    });

    [Fact]
    public Task NamesAreLeftOutOnlyWhenTheyDontFitAndPointingSaysWhich() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        Runners().Shown.Should().Be(3, "the usual window has room for all three");
        ui.Window.Width = ui.Window.MinWidth;
        ui.Settle();
        Runners().Shown.Should().Be(3, "so does the smallest");

        ui.Drag(ui.Named<Thumb>("MiddleEdge"), 600, 0);
        Runners().Shown.Should().BeLessThan(3);
        Control more = Runners().More!;
        ToolTip.GetTip(more).Should().Be(Runners().Shown == 2 ? "charlie" : "alpha, charlie");
        ui.PointAt(more);
        ui.Window.InputHitTest(ui.Center(more)).Should().Match<object>(hit => more.IsVisualAncestorOf((Avalonia.Visual)hit) || hit == more, "the +1 itself can be pointed at");

        Tags("charlie").Shown.Should().Be(4, "the runners are wide now");
        ui.Drag(ui.Named<Thumb>("MiddleEdge"), -600, 0);
        Tags("charlie").Shown.Should().BeLessThan(4);
        Runners().Shown.Should().Be(3);

        Views.FitPanel Runners() => Row(ui, 4).GetVisualDescendants().OfType<Views.FitPanel>().Single();
        Views.FitPanel Tags(string name) => ui.Named<ItemsControl>("RunnerList").GetVisualDescendants().OfType<Views.FitPanel>().Single(f => f.DataContext is RunnerRowViewModel r && r.Name == name);
    });

    [Fact]
    public Task DraggingItsEdgesResizesItAndThatIsRemembered() => TestApp.Run(() =>
    {
        var settings = new MemorySettings { Stored = AppSettings.Default with { OpenPage = "Unreal" } };
        using (UiHarness ui = Open(settings: settings))
        {
            ui.Drag(ui.Named<Thumb>("TopEdge"), 0, -160);
            ui.Drag(ui.Named<Thumb>("MiddleEdge"), 60, 0);
            Size(ui).Should().Be((360, 352));
            (settings.Stored.RunnersWidth, settings.Stored.RunnersHeight).Should().Be((360, 352));
        }
        using (UiHarness ui = Open(settings: settings))
        {
            Size(ui).Should().Be((360, 352));
            ui.Window.Height = ui.Window.MinHeight;
            ui.Settle();
            Size(ui).Height.Should().BeLessThan(352, "a small window keeps room for the processes");
            ui.Named<ListBox>("List").Bounds.Height.Should().BeGreaterThan(40);
            ui.Window.Height = 760;
            ui.Settle();
            Size(ui).Height.Should().Be(352, "it comes back with the room");

            ui.Drag(ui.Named<Thumb>("TopEdge"), 0, -2000);
            ui.Named<ListBox>("List").Bounds.Height.Should().BeGreaterThan(40);
            ui.Drag(ui.Named<Thumb>("TopEdge"), 0, 2000);
            Size(ui).Height.Should().Be(96);
        }

        static (double Width, double Height) Size(UiHarness ui)
        {
            var lists = ui.Named<Grid>("RunnersLists");
            return (lists.ColumnDefinitions[0].ActualWidth, lists.RowDefinitions[1].ActualHeight);
        }
    });

    [Fact]
    public Task ButtonsActOnTheirOwnRunWithOneClick() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        ui.Click(Act(ui, 3));
        ui.Click(Act(ui, 4));
        ui.Named<ListBox>("RunList").ScrollIntoView(6);
        ui.Settle();
        ui.Click(Act(ui, 7));
        ui.Named<ListBox>("RunList").ScrollIntoView(0);
        ui.Settle();
        ui.Until(() => ui.GitHub.Acted.Count == 3);
        ui.GitHub.Acted.Should().BeEquivalentTo([(RunAction.Cancel, "acme/starfall", 3L), (RunAction.RerunFailed, "acme/burrow", 4L), (RunAction.RerunAll, "acme/burrow", 7L)]);
        ui.GitHub.Opened.Should().BeEmpty("a click on the button isn't a click on the row");
        (Act(ui, 3).Content, Act(ui, 3).IsEnabled, Act(ui, 4).Content).Should().Be(("Cancelling", false, "Starting"));

        ui.ReadGitHub();
        Run(ui, 3).ButtonText.Should().Be("Cancelling", "GitHub hasn't done it yet");
        ui.Click(Act(ui, 3));
        ui.GitHub.Acted.Should().HaveCount(3, "it was asked already");

        ui.GitHub.Change(4, r => r with { State = "in_progress", Attempt = 2, MinutesAgo = 0 });
        ui.PointAt(ui.Named<ListBox>("Rail"));
        ui.ReadGitHub();
        ui.ViewModel.Runners.Runs.Select(r => r.Id).Take(2).Should().Equal(1, 4);
        (Run(ui, 4).ButtonText, Run(ui, 4).CanAct).Should().Be(("Cancel", true));
    });

    [Fact]
    public Task APassedRunIsReRunOnlyFromTheMenu() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        Act(ui, 5).IsVisible.Should().BeFalse();
        ui.ViewModel.Runners.RerunAllCommand.Execute(Run(ui, 3));
        ui.ViewModel.Runners.RerunAllCommand.Execute(Run(ui, 5));
        ui.Until(() => ui.GitHub.Acted.Count > 0);
        ui.GitHub.Acted.Should().Equal((RunAction.RerunAll, "acme/starfall", 5L));
    });

    [Fact]
    public Task ClickingARunOpensIt() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        ui.Click(Row(ui, 4));
        ui.GitHub.Opened.Should().Equal("https://github.com/acme/burrow/actions/runs/4");
    });

    [Fact]
    public Task GitHubSayingNoIsShown() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        ui.GitHub.Refusal = new GitHubException(GitHubProblem.Unreachable, "too old to re-run");
        ui.Click(Act(ui, 4));
        ui.Until(() => ui.ViewModel.LastKill is not null);
        ui.Settle();
        ui.Named<TextBlock>("KillText").Text.Should().Be("Couldn't re-run burrow CI: too old to re-run");
        Act(ui, 4).IsEnabled.Should().BeTrue();
    });

    [Fact]
    public Task RowsAndButtonsKeepStillUnderThePointer() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        long[] before = [.. ui.ViewModel.Runners.Runs.Select(r => r.Id)];
        ui.PointAt(Act(ui, 3));
        lock (ui.GitHub.Runs)
        {
            ui.GitHub.Runs.RemoveAll(r => r.Id == 1);
            ui.GitHub.Runs.Add(new(9, "runes", "CI", "queued", "", 0));
        }
        ui.GitHub.Change(3, r => r with { State = "failure", Took = 6 });
        ui.ReadGitHub();
        ui.ReadGitHub();
        ui.ViewModel.Runners.Runs.Select(r => r.Id).Should().Equal([.. before, 9]);
        Run(ui, 1).HasLeft.Should().BeTrue();
        Act(ui, 3).IsEnabled.Should().BeFalse("a click meant to cancel must not re-run");
        ui.Click(Act(ui, 3));
        ui.GitHub.Acted.Should().BeEmpty();

        ui.PointAt(ui.Named<ListBox>("Rail"));
        ui.ViewModel.Runners.Runs.Select(r => r.Id).Should().Equal(9, 2, 3, 4, 5, 6, 7);
        (Run(ui, 3).ButtonText, Run(ui, 3).CanAct).Should().Be(("Re-run", true));
    });

    [Fact]
    public Task ItMakesRoomForAProcesssDetailsAndRemembersBeingClosed() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        Lists().Should().BeTrue();
        double height = ui.Named<ListBox>("List").Bounds.Height;
        ui.Click(ui.RowOf(11));
        (Lists(), ui.Named<Border>("Details").IsVisible, ui.Named<StackPanel>("RunnerSummary").IsVisible).Should().Be((false, true, true));
        ui.Named<ListBox>("List").Bounds.Height.Should().BeApproximately(height, 20, "one takes the other's place");
        ui.Settings.Stored.RunnersOpen.Should().BeTrue("the user didn't close it");

        ui.Click(ui.Named<Button>("RunnersHead"));
        (Lists(), ui.Page(Engine.Unreal).HasSelection).Should().Be((true, false));
        ui.Click(ui.Named<Button>("RunnersHead"));
        (Lists(), ui.Settings.Stored.RunnersOpen).Should().Be((false, false));

        bool Lists() => ui.Named<Grid>("RunnersLists").IsVisible;
    });

    [Fact]
    public Task ItIsUnderEveryListButNotSettingsAndCanBeTurnedOff() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        foreach (PageViewModel page in ui.ViewModel.Pages)
        {
            ui.ViewModel.SelectedPage = page;
            ui.Settle();
            Shown().Should().Be(page is ProcessPageViewModel);
        }
        ui.Named<ToggleSwitch>("ShowRunners").IsChecked = false;
        ui.ViewModel.SelectedPage = ui.ViewModel.Pages[0];
        ui.Settle();
        (Shown(), ui.Settings.Stored.ShowRunners).Should().Be((false, false));

        bool Shown() => ui.Window.GetVisualDescendants().OfType<Views.RunnersPanelView>().Single().IsVisible;
    });

    [Fact]
    public Task MissingGhOffersToGetIt() => TestApp.Run(() =>
    {
        using UiHarness ui = Open(new FakeGitHub { Problem = GitHubProblem.NotInstalled });
        ui.Named<TextBlock>("NoticeTitle").Text.Should().Be("GitHub CLI isn't installed");
        ui.Click(ui.Named<Button>("GetGh"));
        ui.GitHub.Opened.Should().Equal("https://cli.github.com/");
        ui.Named<Button>("SignIn").IsVisible.Should().BeFalse();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task SigningInShowsTheCodeThenTheRunners(bool permission) => TestApp.Run(() =>
    {
        using UiHarness ui = Open(new FakeGitHub { Problem = permission ? GitHubProblem.NeedsPermission : GitHubProblem.SignedOut });
        ui.Named<TextBlock>("NoticeTitle").Text.Should().Be(permission ? "GitHub needs one more permission" : "You're not signed in to GitHub");
        ui.Click(ui.Named<Button>("SignIn"));
        ui.Until(() => ui.ViewModel.Runners.Code is not null);
        ui.Settle();
        ui.Named<SelectableTextBlock>("SignInCode").Text.Should().Be("AB12-CD34");

        ui.Click(ui.Named<Button>("CancelSignIn"));
        ui.Until(() => !ui.ViewModel.Runners.IsSigningIn);
        ui.Settle();
        ui.ViewModel.LastKill.Should().BeNull("cancelling isn't a failure");

        ui.Click(ui.Named<Button>("SignIn"));
        ui.GitHub.Problem = null;
        ui.GitHub.SignIn.SetResult();
        ui.Until(() => ui.ViewModel.Runners.Runners.Count == 3);
        ui.Settle();
        (ui.Named<Border>("RunnersNotice").IsVisible, ui.GitHub.AskedForPermission).Should().Be((false, permission));
    });

    [Fact]
    public Task TheLastListsStayWhileGitHubCantBeReached() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        ui.GitHub.Problem = GitHubProblem.Unreachable;
        ui.ReadGitHub();
        (ui.ViewModel.Runners.Runs.Count, ui.Named<TextBlock>("StaleText").Text).Should().Be((7, "Couldn't reach GitHub"));
        ui.GitHub.Problem = null;
        ui.ReadGitHub();
        ui.Named<TextBlock>("StaleText").Text.Should().BeEmpty();
    });

    [Fact]
    public Task ItReadsEveryMinuteAndWhenAskedButNotOnEveryFocus() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        int before = ui.GitHub.Readings;
        using var stop = new CancellationTokenSource();
        Task running = ui.ViewModel.Runners.RunAsync(() => true, stop.Token);
        Readings(1, "at the start");
        ui.ViewModel.LookedAt();
        Readings(1, "it was just read");
        ui.Time.Advance(RunnersPanelViewModel.Recent);
        ui.ViewModel.LookedAt();
        Readings(2, "the window was focused");
        ui.Time.Advance(RunnersPanelViewModel.Pace);
        Readings(3, "a minute passed");
        ui.Click(ui.Named<Button>("RefreshButton"));
        Readings(4, "the Refresh button");
        ui.ViewModel.Settings.ShowRunners = false;
        ui.Time.Advance(RunnersPanelViewModel.Pace);
        Readings(4, "it's turned off");
        stop.Cancel();
        ui.Until(() => running.IsCompleted);

        void Readings(int count, string why)
        {
            for (int i = 0; i < 10; i++)
                ui.Settle();
            (ui.GitHub.Readings - before).Should().Be(count, why);
        }
    });

    /// <summary>Draws the panel's states, when TASKKILLR_SHOTS names a folder.</summary>
    [Fact]
    public Task Screenshots() => TestApp.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("TASKKILLR_SHOTS") is not { Length: > 0 } folder)
            return;
        Directory.CreateDirectory(folder);
        using (UiHarness ui = Open())
        {
            Shoot(ui, "runners");
            (ui.Window.Width, ui.Window.Height) = (ui.Window.MinWidth, ui.Window.MinHeight);
            Shoot(ui, "runners-smallest");
            ui.Drag(ui.Named<Thumb>("MiddleEdge"), 600, 0);
            Shoot(ui, "runners-squeezed");
            (ui.Window.Width, ui.Window.Height) = (1420, 760);
            ui.Settle();
            ui.Click(ui.RowOf(11));
            Shoot(ui, "runners-details");
        }
        foreach (GitHubProblem problem in new[] { GitHubProblem.NotInstalled, GitHubProblem.SignedOut, GitHubProblem.NeedsPermission })
        {
            using UiHarness ui = Open(new FakeGitHub { Problem = problem });
            Shoot(ui, "runners-" + problem);
            if (problem != GitHubProblem.SignedOut)
                continue;
            ui.Click(ui.Named<Button>("SignIn"));
            ui.Until(() => ui.ViewModel.Runners.Code is not null);
            Shoot(ui, "runners-code");
        }

        void Shoot(UiHarness ui, string name)
        {
            ui.Settle();
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            ui.Window.CaptureRenderedFrame()!.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    });
}
