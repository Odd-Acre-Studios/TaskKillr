using Avalonia.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using TaskKillr.App.ViewModels;
using TaskKillr.Core.Processes;
using TaskKillr.Core.Settings;

namespace TaskKillr.App.Tests;

public sealed class WindowTests
{
    private static FakeMachine Busy()
    {
        const long mb = 1024 * 1024;
        var machine = new FakeMachine();
        machine.Add(5, "pwsh.exe", upMinutes: 600);
        machine.Add(10, "UnrealEditor.exe", 5, @"UnrealEditor.exe ""E:\Games\Starfall\Starfall.uproject""", 134,
            p => p with { Memory = 6120 * mb, GpuMemory = 3480 * mb, Handles = 5210, Threads = 212, Ports = ["1985", "6776/udp"] });
        machine.Add(11, "ShaderCompileWorker.exe", 10, null, 3, p => p with { Memory = 212 * mb, Handles = 240, Threads = 9 });
        machine.Add(12, "zenserver.exe", 10, null, 133, p => p with { Memory = 388 * mb, Handles = 900, Threads = 60, Ports = ["8558"] });
        machine.Add(13, "ShaderCompileWorker.exe", 4000, null, 95, p => p with { Memory = 79 * mb, Handles = 233, Threads = 7 });
        machine.Add(14, "UnrealEditor-Cmd.exe", 4001, @"UnrealEditor-Cmd.exe ""E:\Games\Starfall\Starfall.uproject"" -run=Cook -unattended", 48,
            p => p with { Memory = 2210 * mb, Handles = 1804, Threads = 88 });
        machine.Add(20, "Unity.exe", 5, @"Unity.exe -projectPath E:\Games\Burrow", 20);
        machine.Add(30, "dotnet.exe", 5, "dotnet run", 5);
        return machine;
    }

    [Fact]
    public Task EachEngineHasItsPageAndOrphansShowInTheRail() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy());
        ProcessPageViewModel unreal = ui.Page(Engine.Unreal);
        (unreal.Count, unreal.Orphans, unreal.OrphanText).Should().Be((5, 2, "2 orphaned"));
        unreal.Rows.Take(2).Should().OnlyContain(r => r.IsOrphaned, "orphans come first");
        (ui.Page(Engine.Unity).Count, ui.Page(Engine.Godot).Count, ui.Page(Engine.DotNet).Count, ui.Page(Engine.Global).Count).Should().Be((1, 0, 1, 0));
        ui.Named<ListBox>("Rail").GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("orphan") && b.IsVisible).Should().Be(1);
    });

    [Fact]
    public Task OneClickKills() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy());
        ui.Click(ui.KillButton(13));
        ui.Until(() => ui.ViewModel.LastKill is not null);
        ui.Settle();
        ui.Machine.Ids.Should().NotContain(13).And.Contain([10, 11, 12, 14]);
        ui.Named<TextBlock>("KillText").Text.Should().Be("Killed ShaderCompileWorker.exe (13).");
    });

    [Fact]
    public Task AKillsMessageClearsItselfButNotANewerOnes() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy());
        double height = ui.Named<ListBox>("List").Bounds.Height;
        Kill(13);
        ui.Named<ListBox>("List").Bounds.Height.Should().Be(height, "the message must not move the list");
        ui.Time.Advance(TimeSpan.FromSeconds(5));
        Kill(14);
        ui.Time.Advance(TimeSpan.FromSeconds(5));
        ui.Settle();
        ui.ViewModel.LastKill!.Text.Should().Contain("(14)", "only the first message's time is up");
        ui.Time.Advance(TimeSpan.FromSeconds(3));
        ui.Until(() => ui.ViewModel.LastKill is null);
        ui.Settle();
        ui.Named<Border>("KillBar").IsVisible.Should().BeFalse();

        void Kill(int id)
        {
            ui.Click(ui.KillButton(id));
            ui.Until(() => ui.ViewModel.LastKill?.Text.Contains($"({id})") == true);
            ui.Settle();
        }
    });

    [Fact]
    public Task PillsFilterByTheProjectsInTheList() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy());
        ProcessPageViewModel page = ui.Page(Engine.Unreal);
        Pills().Should().Equal("All 5", "burrow 1", "starfall 4");

        ui.Click(Pill("starfall"));
        page.Rows.Should().HaveCount(4).And.OnlyContain(r => r.Project == "starfall");
        (page.Count, page.Orphans).Should().Be((5, 2), "the rail still counts everything");

        ui.Click(Pill("burrow"));
        page.Rows.Select(r => r.Id).Should().Equal(13);
        ui.Machine.End(13);
        ui.Refresh();
        page.Rows.Should().BeEmpty("the filter stays until it's changed");
        Pills().Should().Equal("All 4", "burrow 0", "starfall 4");
        ui.Named<TextBlock>("EmptyText").Text.Should().Be("Nothing running for this project");

        ui.Click(Pill("burrow"));
        page.Rows.Should().HaveCount(4, "clicking the current one shows everything");
        Pills().Should().Equal("All 4", "starfall 4");
        ui.Page(Engine.Global).Filters.Should().BeEmpty("nothing there has a known project");

        Button Pill(string name) => ui.Named<ItemsControl>("Filters").GetVisualDescendants().OfType<Button>()
            .Single(b => ((ProjectFilterViewModel)b.DataContext!).Label == name);
        IEnumerable<string> Pills() => page.Filters.Select(f => $"{f.Label} {f.Count}");
    });

    [Fact]
    public Task RowsKeepStillUnderThePointer() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy());
        ProcessPageViewModel page = ui.Page(Engine.Unreal);
        int[] before = [.. page.Rows.Select(r => r.Id)];
        ui.PointAt(ui.KillButton(before[2]));

        ui.Machine.End(before[0]);
        ui.Machine.Add(15, "ShaderCompileWorker.exe", 4002, upMinutes: 300);
        ui.Refresh();
        page.Rows.Select(r => r.Id).Should().Equal([.. before, 15], "a row that moved would put another process under the click");
        page.Rows[0].HasEnded.Should().BeTrue();
        ui.KillButton(before[0]).IsEnabled.Should().BeFalse();

        ui.PointAt(ui.Named<ListBox>("Rail"));
        page.Rows[0].Id.Should().Be(15, "the pointer left, so the new orphan takes its place");
        page.Rows.Should().NotContain(r => r.Id == before[0]);
    });

    [Fact]
    public Task SelectingARowShowsWhereItCameFromAndItsFiles() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy());
        ui.Click(ui.RowOf(11));
        ProcessPageViewModel page = ui.Page(Engine.Unreal);
        ui.Until(() => page.Files.Count == 2);
        page.Selected!.StartedBy.Should().Be("Started by UnrealEditor.exe (10)");
        ui.Refresh();
        page.Selected!.Id.Should().Be(11, "a refresh keeps the selection");
    });

    [Fact]
    public Task SortingIsRememberedAndTurnsAround() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy());
        ProcessPageViewModel page = ui.Page(Engine.Unreal);
        page.SortCommand.Execute(SortColumn.Project);
        page.Rows.Select(r => r.Project).Should().Equal("burrow", "starfall", "starfall", "starfall", "starfall");
        page.SortCommand.Execute(SortColumn.Memory);
        page.Rows.Select(r => r.Id).Should().Equal(14, 13, 10, 12, 11);
        page.SortCommand.Execute(SortColumn.Memory);
        page.Rows.Select(r => r.Id).Should().Equal(13, 14, 11, 12, 10);
        (ui.Settings.Stored.SortBy, ui.Settings.Stored.SortDescending).Should().Be((SortColumn.Memory, false));
    });

    [Fact]
    public Task TheRailStartsWithGlobalAndEndsWithSettingsAtTheFoot() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy(), new MemorySettings());
        ui.ViewModel.Pages.Select(p => p.Title).Should().Equal("Global", ".NET", "Unity", "Unreal", "Godot", "Settings");
        ui.ViewModel.SelectedPage.Title.Should().Be("Global", "nothing was open before");
        var rail = ui.Named<ListBox>("Rail");
        double[] tops = [.. ui.ViewModel.Pages.Select(p => rail.ContainerFromItem(p)!.Bounds.Top)];
        tops.Should().BeInAscendingOrder();
        (tops[1] - tops[0]).Should().BeGreaterThan(tops[2] - tops[1], "a line sets Global apart");
        rail.ContainerFromItem(ui.ViewModel.Settings)!.Bounds.Bottom.Should().BeGreaterThan(rail.Bounds.Height - 10);
        ui.Click(rail.ContainerFromItem(ui.ViewModel.Settings)!);
        ui.Settings.Stored.OpenPage.Should().Be("Settings");
    });

    [Fact]
    public Task TheWindowComesBackWhereItWas() => TestApp.Run(() =>
    {
        var settings = new MemorySettings();
        using (var first = new UiHarness(Busy(), settings))
        {
            first.Window.Position = new PixelPoint(120, 60);
            (first.Window.Width, first.Window.Height) = (1360, 640);
            first.ViewModel.SelectedPage = first.Page(Engine.Unity);
            first.Settle();
        }
        settings.Stored.Window.Should().Be(new WindowPlacement(120, 60, 1360, 640));
        using (var second = new UiHarness(Busy(), settings))
        {
            (second.Window.Position, second.Window.ClientSize).Should().Be((new PixelPoint(120, 60), new Size(1360, 640)));
            second.ViewModel.SelectedPage.Title.Should().Be("Unity");
            second.Window.WindowState = WindowState.Maximized;
            second.Settle();
        }
        settings.Stored.Window!.Maximized.Should().BeTrue();
        using var third = new UiHarness(Busy(), settings);
        third.Window.WindowState.Should().Be(WindowState.Maximized);
    });

    [Fact]
    public Task SettingsSaveAsTheyChange() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy());
        ui.ViewModel.SelectedPage = ui.ViewModel.Settings;
        ui.Settle();
        ui.Named<TextBox>("Programs").Text = "node, python";
        ui.Named<ComboBox>("Refresh").SelectedItem = 30;
        ui.Settle();
        ui.Settings.Stored.ExtraPrograms.Should().Equal("node", "python");
        ui.Settings.Stored.RefreshSeconds.Should().Be(30);
    });

    [Fact]
    public Task TheListRefreshesEveryMinuteAndAtOnceWhenLookedAt() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy());
        using var stop = new CancellationTokenSource();
        int before = ui.Machine.Reads;
        Task running = ui.ViewModel.RunAsync(() => true, stop.Token);
        Reads(1, "at the start");
        Pass(2);
        Reads(2, "processor use needs a second reading");
        Pass(59);
        Reads(2, "a minute isn't up");
        Pass(1);
        Reads(3, "a minute is up");
        ui.ViewModel.RefreshNow();
        Reads(4, "the window was focused");
        ui.ViewModel.Settings.RefreshSeconds = 2;
        Reads(5, "a new pace starts at once");
        Pass(2);
        Reads(6, "the new pace");
        ui.Click(ui.Named<Button>("RefreshButton"));
        Reads(7, "the Refresh button");
        ui.Until(() => ui.ViewModel.LastRead == $"Updated {ui.Time.GetLocalNow():T}");
        ui.Window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
        Reads(8, "F5");
        stop.Cancel();
        ui.Until(() => running.IsCompleted);

        void Pass(int seconds) => ui.Time.Advance(TimeSpan.FromSeconds(seconds));

        void Reads(int count, string why)
        {
            for (int i = 0; i < 20; i++)
                ui.Settle();
            (ui.Machine.Reads - before).Should().Be(count, why);
        }
    });

    [Fact]
    public Task AnUpdateIsOfferedAndInstalled() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy());
        ui.Updater.Offered = "9.9.9";
        ui.ViewModel.Settings.CheckForUpdatesCommand.Execute(null);
        ui.Settle();
        bool closed = false;
        ui.Window.Closed += (_, _) => closed = true;
        ui.Click(ui.Named<Button>("InstallUpdateButton"));
        closed.Should().BeTrue("the window closes the normal way");
        ui.Updater.Installs.Should().BeEmpty("everything is saved first");
        ui.Running.Dispose();
        ui.Updater.Installs.Should().Equal(true);
    });

    [Fact]
    public Task DamagedSettingsAreKeptAndToldToTheUser() => TestApp.Run(() =>
    {
        using var ui = new UiHarness(Busy(), new MemorySettings("{ \"refreshSeconds\": 30, "));
        ui.Named<TextBlock>("KillText").Text.Should().Contain("settings.json.unreadable-20270101T120000Z");
        ui.Click(ui.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Content is "Dismiss"));
        ui.Named<Border>("KillBar").IsVisible.Should().BeFalse();
    });

    /// <summary>Draws the pages for a person to look at, when TASKKILLR_SHOTS names a folder.</summary>
    [Fact]
    public Task Screenshots() => TestApp.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("TASKKILLR_SHOTS") is not { Length: > 0 } folder)
            return;
        Directory.CreateDirectory(folder);
        using var ui = new UiHarness(Busy());
        ui.Click(ui.RowOf(14));
        ui.Until(() => ui.Page(Engine.Unreal).Files.Count == 2);
        ui.Click(ui.KillButton(13));
        ui.Until(() => ui.ViewModel.LastKill is not null);
        ui.Refresh();
        Shoot("unreal");
        ui.ViewModel.SelectedPage = ui.Page(Engine.Godot);
        Shoot("empty");
        ui.ViewModel.SelectedPage = ui.Page(Engine.DotNet);
        Shoot("dotnet");
        ui.ViewModel.SelectedPage = ui.ViewModel.Settings;
        Shoot("settings");
        using var damaged = new UiHarness(Busy(), new MemorySettings("{ \"refreshSeconds\": 30, "));
        damaged.Settle();
        using (var file = File.Create(Path.Combine(folder, "settings-damaged.png")))
            damaged.Window.CaptureRenderedFrame()!.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());

        void Shoot(string name)
        {
            ui.Settle();
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            ui.Window.CaptureRenderedFrame()!.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    });
}
