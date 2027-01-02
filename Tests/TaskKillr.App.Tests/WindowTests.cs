using Avalonia.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.VisualTree;
using System.Text.RegularExpressions;
using Avalonia.Media;
using TaskKillr.App.Screens;
using TaskKillr.App.ViewModels;
using TaskKillr.Core.Processes;
using TaskKillr.Core;
using TaskKillr.Core.Settings;
using TaskKillr.Core.Updates;
using TaskKillr.Core.Windows;
using TaskKillr.App.Services;

namespace TaskKillr.App.Tests;

public sealed class WindowTests
{
    private static PretendMachine Busy()
    {
        const long mb = 1024 * 1024;
        PretendMachine machine = new PretendMachine();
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
        using UiHarness ui = new UiHarness(Busy());
        ProcessPageViewModel unreal = ui.Page(Engine.Unreal);
        (unreal.Count, unreal.Orphans, unreal.OrphanText).Should().Be((5, 2, "2"));
        unreal.Rows.Take(2).Should().OnlyContain(r => r.IsOrphaned, "orphans come first");
        (ui.Page(Engine.Unity).Count, ui.Page(Engine.Godot).Count, ui.Page(Engine.DotNet).Count, ui.Page(Engine.Global).Count).Should().Be((1, 0, 1, 0));
        ui.Named<ItemsControl>("Rail").GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("pill") && b.IsVisible).Should().Be(1);
    });

    [Fact]
    public Task OneClickKills() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
        ui.Click(ui.KillButton(13));
        ui.Until(() => ui.Messages.Count > 0);
        ui.Machine.Ids.Should().NotContain(13).And.Contain([10, 11, 12, 14]);
        ui.Messages.Should().Equal("Killed ShaderCompileWorker.exe (13).");
    });

    [Fact]
    public Task AKillsMessageClearsItselfButNotANewerOnes() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
        Rect list = Place();
        Kill(13);
        Place().Should().Be(list, "the message must not move the list");
        ui.Time.Advance(TimeSpan.FromSeconds(5));
        Kill(14);
        ui.Time.Advance(TimeSpan.FromSeconds(5));
        ui.Settle();
        ui.Messages.Should().ContainSingle().Which.Should().Contain("(14)", "only the first message's time is up");
        ui.Time.Advance(TimeSpan.FromSeconds(3));
        ui.Until(() => ui.Messages.Count == 0);

        Rect Place() => new(ui.Named<ListBox>("List").TranslatePoint(default, ui.Window)!.Value, ui.Named<ListBox>("List").Bounds.Size);

        void Kill(int id)
        {
            ui.Click(ui.KillButton(id));
            ui.Until(() => ui.Messages.Any(text => text!.Contains($"({id})")));
            ui.Settle();
        }
    });

    [Fact]
    public Task PillsFilterByTheProjectsInTheList() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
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
        using UiHarness ui = new UiHarness(Busy());
        ProcessPageViewModel page = ui.Page(Engine.Unreal);
        int[] before = [.. page.Rows.Select(r => r.Id)];
        ui.PointAt(ui.KillButton(before[2]));

        ui.Machine.End(before[0]);
        ui.Machine.Add(15, "ShaderCompileWorker.exe", 4002, upMinutes: 300);
        ui.Refresh();
        page.Rows.Select(r => r.Id).Should().Equal([.. before, 15], "a row that moved would put another process under the click");
        page.Rows[0].HasEnded.Should().BeTrue();
        ui.KillButton(before[0]).IsEnabled.Should().BeFalse();

        ui.PointAt(ui.Named<ItemsControl>("Rail"));
        page.Rows[0].Id.Should().Be(15, "the pointer left, so the new orphan takes its place");
        page.Rows.Should().NotContain(r => r.Id == before[0]);
    });

    [Fact]
    public Task SelectingARowShowsWhereItCameFromAndItsFiles() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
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
        using UiHarness ui = new UiHarness(Busy());
        ProcessPageViewModel page = ui.Page(Engine.Unreal);
        Sort(SortColumn.Project);
        page.Rows.Select(r => r.Project).Should().Equal("burrow", "starfall", "starfall", "starfall", "starfall");
        Sort(SortColumn.Memory);
        page.Rows.Select(r => r.Id).Should().Equal(14, 13, 10, 12, 11);
        Sort(SortColumn.Memory);
        page.Rows.Select(r => r.Id).Should().Equal(13, 14, 11, 12, 10);
        (ui.Settings.Stored.SortBy, ui.Settings.Stored.SortDescending).Should().Be((SortColumn.Memory, false));

        void Sort(SortColumn column) => ui.Click(ui.Window.GetVisualDescendants().OfType<Button>().Single(button => button.CommandParameter is SortColumn of && of == column));
    });

    [Fact]
    public Task TheRailStartsWithGlobalAndEndsWithTheVersionAndSettings() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy(), new MemorySettings());
        ui.ViewModel.Page.Title.Should().Be("Global", "nothing was open before");
        string[] pages = ["Global", ".NET", "Unity", "Unreal", "Godot"];
        double[] tops = [.. pages.Select(page => Top(ui.RailEntry(page))), Top(ui.Named<Button>("Version")), Top(ui.RailEntry("Settings"))];
        tops.Should().BeInAscendingOrder();
        (tops[1] - tops[0]).Should().BeGreaterThan(tops[2] - tops[1], "a line sets Global apart");
        tops[^1].Should().BeGreaterThan(ui.Window.ClientSize.Height - 80);

        ui.Open("Settings");
        ui.RailEntry("Settings").Classes.Should().Contain("on");
        ui.RailEntry("Global").Classes.Should().NotContain("on");
        ui.Settings.Stored.OpenPage.Should().Be("Settings");
        ui.Open("Godot");
        ui.Press(PhysicalKey.Comma, RawInputModifiers.Control);
        ui.RailEntry("Settings").Classes.Should().Contain("on");

        double Top(Control control) => control.TranslatePoint(default, ui.Window)!.Value.Y;
    });

    [Fact]
    public Task TheWindowComesBackWhereItWas() => TestApp.Run(() =>
    {
        MemorySettings settings = new MemorySettings();
        using (UiHarness first = new UiHarness(Busy(), settings))
        {
            first.Window.Position = new PixelPoint(120, 60);
            (first.Window.Width, first.Window.Height) = (1360, 660);
            first.Open("Unity");
            first.Settle();
        }
        settings.Stored.Window.Should().Be(new WindowPlacement(120, 60, 1360, 660));
        using (UiHarness second = new UiHarness(Busy(), settings))
        {
            (second.Window.Position, second.Window.ClientSize).Should().Be((new PixelPoint(120, 60), new Size(1360, 660)));
            second.ViewModel.Page.Title.Should().Be("Unity");
            second.Window.WindowState = WindowState.Maximized;
            second.Settle();
        }
        settings.Stored.Window!.Maximized.Should().BeTrue();
        using UiHarness third = new UiHarness(Busy(), settings);
        third.Window.WindowState.Should().Be(WindowState.Maximized);
    });

    [Fact]
    public Task TheListRefreshesEveryMinuteAndAtOnceWhenLookedAt() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
        using CancellationTokenSource stop = new CancellationTokenSource();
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
            {
                ui.Settle();
                Thread.Sleep(20); // the reading itself goes on beside the window
            }
            (ui.Machine.Reads - before).Should().Be(count, why);
        }
    });

    [Fact]
    public Task AnUpdateIsOfferedAndInstalled() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
        ui.Updater.Offered = "9.9.9";
        ui.Time.Advance(UpdateService.FirstCheck);
        ui.Settle();
        ui.Named<Button>("Version").Content.Should().Be("Restart and install");
        bool closed = false;
        ui.Window.Closed += (_, _) => closed = true;
        ui.Click(ui.Named<Button>("Version"));
        closed.Should().BeTrue("the window closes the normal way");
        ui.Updater.Installs.Should().BeEmpty("everything is saved first");
        ui.Running.Dispose();
        ui.Updater.Installs.Should().Equal(true);
    });

    [Fact]
    public Task DamagedSettingsAreKeptAndToldToTheUser() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy(), new MemorySettings("{ \"refreshSeconds\": 30, "));
        ui.Messages.Should().ContainSingle().Which.Should().Contain("settings.json.unreadable-20270101T120000Z");
        ui.Click(ui.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Content is "Dismiss"));
        ui.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task OnlyAReleasedCopyKnowsItsPageOnGitHub() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy(), copy: Copy.Dev);
        ui.Window.Title.Should().Be("TaskKillr (dev)");
        ui.Named<Button>("Version").Content.Should().Be("Version " + AppHost.Version);
        ui.Named<Button>("Version").IsEffectivelyEnabled.Should().Be(AppHost.RepositoryUrl.Length > 0);
    });

    [Fact]
    public Task TheMenuKillsOnlyThatOne() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
        ui.RightClick(ui.RowOf(10));
        ui.Press(PhysicalKey.ArrowDown);
        ui.Press(PhysicalKey.ArrowDown);
        ui.Press(PhysicalKey.Enter);
        ui.Until(() => ui.Messages.Count > 0);
        ui.Machine.Ids.Should().NotContain(10).And.Contain([11, 12], "what it started is left alone");
    });

    [Fact]
    public Task DeleteKillsThePickedRow() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
        ui.Click(ui.RowOf(13));
        ui.Press(PhysicalKey.Delete);
        ui.Until(() => ui.Messages.Count > 0);
        ui.Machine.Ids.Should().NotContain(13);
    });

    [Fact]
    public Task TheTrayShowsTheWindowOpensSettingsAndQuits() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
        ui.Window.WindowState = WindowState.Minimized;
        Choose("Settings");
        ui.Window.WindowState.Should().Be(WindowState.Normal);
        ui.RailEntry("Settings").Classes.Should().Contain("on");

        bool closed = false;
        ui.Window.Closed += (_, _) => closed = true;
        Choose("Quit");
        closed.Should().BeTrue();

        void Choose(string text)
        {
            ui.Running.Tray.Menu.Items.OfType<NativeMenuItem>().Single(item => item.Header == text).Command!.Execute(null);
            ui.Settle();
        }
    });

    [Fact]
    public Task APortableCopyStartsWhereItWasIn021AndThenRemembersEachPc() => TestApp.Run(() =>
    {
        MemorySettings settings = new MemorySettings { Stored = AppSettings.Default with { Window = new WindowPlacement(120, 60, 1360, 660) } };
        Place("DESK", new PixelPoint(300, 90)).Should().Be(new PixelPoint(120, 60));
        Place("LAPTOP", new PixelPoint(20, 30)).Should().Be(new PixelPoint(120, 60));
        Place("DESK", new PixelPoint(300, 90)).Should().Be(new PixelPoint(300, 90));

        PixelPoint Place(string pc, PixelPoint next)
        {
            using UiHarness ui = new UiHarness(Busy(), settings, copy: Copy.Portable, pc: pc);
            PixelPoint start = ui.Window.Position;
            ui.Window.Position = next;
            return start;
        }
    });

    /// <summary>What a narrow window has no column for is told about the picked row.</summary>
    [Fact]
    public Task ANarrowWindowKeepsTheColumnsThatMatterMost() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
        Columns().Should().Equal("PROCESS", "PROJECT", "PID", "CPU", "MEMORY", "GPU MEM", "HANDLES", "PORTS", "UP");
        ui.Resize(1400, 800);
        Columns().Should().Contain("THREADS");
        ui.Resize(900, 560);
        Columns().Should().Equal("PROCESS", "PROJECT", "CPU", "MEMORY", "UP");
        ui.Named<ListBox>("List").ScrollIntoView(2);
        ui.Settle();
        ui.Click(ui.RowOf(10));
        ui.Named<TextBlock>("Facts").Text.Should().Be("Process 10, 212 threads, 5,210 handles, 3.4 GB graphics memory, ports: 1985, 6776/udp");

        IEnumerable<string?> Columns() => ui.Window.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("column") && button.IsEffectivelyVisible)
            .Select(button => button.GetVisualDescendants().OfType<TextBlock>().First().Text);
    });

    [Fact]
    public Task ItNeverSaysNothingIsRunningBeforeItLooked() => TestApp.Run(() =>
    {
        using Stage stage = new(new StageSetup(World: () => new PretendWorld(new PretendMachine())));
        stage.Named<TextBlock>("EmptyText").Text.Should().Be("Looking at what is running...");
        Task reading = stage.Model.RefreshAsync();
        for (int i = 0; i < 200 && !reading.IsCompleted; i++)
        {
            stage.Settle();
            Thread.Sleep(10);
        }
        stage.Settle();
        stage.Named<TextBlock>("EmptyText").Text.Should().Be("No shared tools running");
    });

    [Theory]
    [InlineData(900, 560)]
    [InlineData(1280, 800)]
    [InlineData(2560, 1080)]
    public Task NothingIsCutOff(double width, double height) => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
        ui.ReadGitHub();
        ui.Resize(width, height);
        Cut().Should().BeEmpty();
        ui.Click(ui.RowOf(14));
        ui.Until(() => ui.Page(Engine.Unreal).Files.Count == 2);
        Cut().Should().BeEmpty();

        IEnumerable<string?> Cut() => ui.Window.GetVisualDescendants().OfType<TextBlock>()
            .Where(text => text.IsEffectivelyVisible && text.TextTrimming == TextTrimming.None && text.Bounds.Width > 0 && text.Bounds.X > -5000)
            .Where(text => text.FindAncestorOfType<Views.FitPanel>() is null)
            .Where(text => text.TextLayout.Width > text.Bounds.Width + 1 || text.GetVisualAncestors().OfType<Control>().Where(around => around.ClipToBounds || around == ui.Window)
                .Any(around => text.TranslatePoint(default, around) is { } left && (left.X < -1 || left.X + text.Bounds.Width > around.Bounds.Width + 1)))
            .Select(text => text.Text);
    });

    /// <summary>Fluent draws the hint of a list with nothing chosen at half strength, and dimmer still while the list can't be used.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TheHintInAListWithNothingChosenIsDrawnAtFullStrength(bool enabled) => TestApp.Run(() =>
    {
        using UiHarness ui = new(Busy());
        ui.Window.Content = new ComboBox { PlaceholderText = "Nothing chosen", IsEnabled = enabled };
        ui.Settle();
        TextBlock hint = ui.All<TextBlock>().Single(text => text.Text == "Nothing chosen");

        hint.GetSelfAndVisualAncestors().Select(visual => visual.Opacity).Should().OnlyContain(opacity => opacity == 1);
        ((ISolidColorBrush)hint.Foreground!).Opacity.Should().Be(1);
    });

    /// <summary>Fluent's own disabled fields are light gray, which glares on this dark page.</summary>
    [Fact]
    public Task FieldsThatCannotBeUsedStayDark() => TestApp.Run(() =>
    {
        using UiHarness ui = new UiHarness(Busy());
        StackPanel fields = new()
        {
            IsEnabled = false,
            Children = { new TextBox { Text = "Text" }, new NumericUpDown { Value = 1 }, new ComboBox(), new CheckBox { IsChecked = true }, new CheckBox() },
        };
        ui.Window.Content = fields;
        ui.Settle();

        IEnumerable<IBrush?> surfaces = fields.GetVisualDescendants().Where(visual => visual.IsEffectivelyVisible).Select(visual => visual switch
        {
            Border border => border.Background,
            ContentPresenter presenter => presenter.Background,
            _ => null,
        });
        surfaces.OfType<ISolidColorBrush>().Where(brush => brush.Color.A * brush.Opacity * brush.Color.G / 255 > 64).Select(brush => brush.Color).Should().BeEmpty();
    });

    [Fact]
    public void OnlyTheThemeFileHasColorValues()
    {
        DirectoryInfo folder = new(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "TaskKillr.slnx")))
            folder = folder.Parent!;
        Directory.EnumerateFiles(Path.Combine(folder.FullName, "Src", "TaskKillr.App"), "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".axaml" or ".cs" && !file.Contains(@"\obj\") && !file.Contains(@"\bin\"))
            .Where(file => Regex.IsMatch(File.ReadAllText(file), "#[0-9A-Fa-f]{6}\\b"))
            .Select(file => Path.GetFileName(file)).Should().Equal("Darkroom.axaml");
    }
}
