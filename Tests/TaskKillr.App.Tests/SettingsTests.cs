using Avalonia.Controls;
using Avalonia.Input;
using TaskKillr.App.Screens;
using TaskKillr.App.Services;
using TaskKillr.Core;
using TaskKillr.Core.Settings;

namespace TaskKillr.App.Tests;

/// <summary>The Settings page, with the "This app" card at its end.</summary>
public sealed class SettingsTests
{
    private static UiHarness Open(Copy copy = Copy.Installed, MemorySettings? settings = null)
    {
        UiHarness ui = new(new PretendMachine(), settings, copy: copy);
        ui.Open("Settings");
        ui.Named<Border>("ThisApp").BringIntoView();
        ui.Settle();
        return ui;
    }

    [Fact]
    public Task EveryChangeIsKeptAtOnce() => TestApp.Run(() =>
    {
        MemorySettings settings = new();
        using (UiHarness ui = new(new PretendMachine(), settings))
        {
            ui.Open("Settings");
            ui.Click(ui.Named<ToggleSwitch>("Games"));
            ui.Click(ui.Named<ToggleSwitch>("ShowRunners"));
            ui.Click(ui.Named<ComboBox>("Refresh"));
            ui.Press(PhysicalKey.ArrowUp);
            ui.Press(PhysicalKey.Enter);
            ui.Click(ui.Named<TextBox>("Folders"));
            ui.Type(@"E:\Builds");
            ui.Press(PhysicalKey.Enter);
            ui.Type(@"D:\Exported games");
            ui.Click(ui.Named<TextBox>("Programs"));
            ui.Type("node, python");
            Check(ui.Settings.Stored);
        }
        Check(settings.Stored);

        static void Check(AppSettings stored)
        {
            (stored.ShowGames, stored.ShowRunners, stored.RefreshSeconds).Should().Be((false, false, 30));
            stored.ProjectFolders.Should().Equal(@"E:\Builds", @"D:\Exported games");
            stored.ExtraPrograms.Should().Equal("node", "python");
        }
    });

    [Fact]
    public Task TheCardChecksForUpdatesAndOpensTheFolders() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        ui.Named<TextBlock>("VersionLine").Text.Should().Be("TaskKillr " + AppHost.Version);
        ui.Click(ui.Named<Button>("CheckForUpdates"));
        ui.Named<TextBlock>("UpdateText").Text.Should().Be("This is the newest version.");
        ui.Click(ui.Named<Button>("OpenLogs"));
        ui.Click(ui.Named<Button>("OpenSettingsFolder"));
        ui.Shell.Opened.Should().Equal(ui.Host.Paths!.Logs, ui.Host.Paths.Root);

        ui.Updater.Offered = "9.9.9";
        ui.Click(ui.Named<Button>("CheckForUpdates"));
        bool closed = false;
        ui.Window.Closed += (_, _) => closed = true;
        ui.Click(ui.Named<Button>("Install"));
        closed.Should().BeTrue();
        ui.Running.Dispose();
        ui.Updater.Installs.Should().Equal(true);
    });

    [Fact]
    public Task StartWithWindowsFollowsTheSwitch() => TestApp.Run(() =>
    {
        using UiHarness ui = Open();
        ToggleSwitch start = ui.Named<ToggleSwitch>("StartWithWindows");
        start.IsChecked.Should().BeFalse("it is off until the user wants it");
        ui.Click(start);
        ui.AutoStart.IsOn.Should().BeTrue();
        ui.Click(start);
        ui.AutoStart.IsOn.Should().BeFalse();

        ui.AutoStart.Failure = new UnauthorizedAccessException("Blocked by policy.");
        ui.Click(start);
        ui.Messages.Should().ContainSingle().Which.Should().Contain("Blocked by policy.");
        start.IsChecked.Should().BeFalse("it goes back");
    });

    [Theory]
    [InlineData(Copy.Portable)]
    [InlineData(Copy.Dev)]
    [InlineData(Copy.Demo)]
    public Task OnlyAnInstalledCopyStartsWithWindows(Copy copy) => TestApp.Run(() =>
    {
        using UiHarness ui = Open(copy);
        ui.Named<ToggleSwitch>("StartWithWindows").IsEffectivelyEnabled.Should().BeFalse();
        ui.Named<TextBlock>("StartWithWindowsHelp").Text.Should().Be("Only an installed copy can start with Windows.");
        ui.Named<Button>("OpenLogs").IsEffectivelyEnabled.Should().Be(copy != Copy.Demo, "the demo keeps nothing");
    });

    [Fact]
    public Task TheDemoRunsOnNothingReal() => TestApp.Run(() =>
    {
        using AppHost demo = PretendWorld.CreateDemo();
        (demo.Title, demo.Paths, demo.AutoStart).Should().Be(("TaskKillr (demo)", null, null));
        demo.Source.Should().BeOfType<PretendMachine>();
        demo.GitHub.Should().BeOfType<PretendGitHub>();
        demo.Source.Read().Should().NotBeEmpty();
    });
}
