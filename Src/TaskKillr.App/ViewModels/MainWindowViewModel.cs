using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskKillr.App.Services;
using TaskKillr.Core;
using TaskKillr.Core.Processes;
using TaskKillr.Core.Settings;
using TaskKillr.Core.Updates;

namespace TaskKillr.App.ViewModels;

/// <summary>The window: the pages, the reading that feeds them, and what the last kill did.</summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly AppHost _host;
    private readonly ProcessPageViewModel[] _lists;
    private bool _reading;
    private CancellationTokenSource _pause = new();

    public MainWindowViewModel(AppHost host)
    {
        _host = host;
        _lists =
        [
            List(Engine.Global, "Global", "M12 3 A9 9 0 1 0 12 21 A9 9 0 1 0 12 3 M3 12 H21 M12 3 C7.5 8 7.5 16 12 21 C16.5 16 16.5 8 12 3",
                "Other tools (native compilers, Java) that nothing ties to one engine."),
            List(Engine.DotNet, ".NET", "M8 7 L3 12 L8 17 M16 7 L21 12 L16 17 M13.5 5 L10.5 19",
                "dotnet, builds, tests and your own apps, when no game engine started them."),
            List(Engine.Unity, "Unity", "M12 3 L20 7.5 V16.5 L12 21 L4 16.5 V7.5 Z M4 7.5 L12 12 L20 7.5 M12 12 V21",
                "The editor, its import workers, shader compilers, script builds and batch runs."),
            List(Engine.Unreal, "Unreal", "M12 3 L20 7.5 V16.5 L12 21 L4 16.5 V7.5 Z M9 8.5 V13.5 A3 3 0 0 0 15 13.5 V8.5",
                "The editor, its commandlets, shader compilers, build tools and servers."),
            List(Engine.Godot, "Godot", "M5 8 L8 4 L10 6 H14 L16 4 L19 8 V16 A3 3 0 0 1 16 19 H8 A3 3 0 0 1 5 16 Z M9 11 V13 M15 11 V13",
                "The editor, headless runs, and games started from it."),
        ];
        Runners = new RunnersPanelViewModel(host, text => LastKill = new KillReport(false, text, 0, false), () =>
        {
            if (SelectedPage is ProcessPageViewModel page)
                page.Selected = null;
        });
        foreach (ProcessPageViewModel page in _lists)
        {
            page.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ProcessPageViewModel.HasSelection))
                    MakeRoom();
            };
        }
        Settings = new SettingsPageViewModel(host, RefreshNow, () =>
        {
            OnPropertyChanged(nameof(ShowRunners));
            Runners.ReadNow();
        });
        _lists[0].HasDivider = true;
        Pages = [.. _lists, Settings];
        SelectedPage = Pages.FirstOrDefault(p => p.Title == host.Settings.Current.OpenPage) ?? Pages[0];
        host.Updates.Changed += state => Banner = UpdateBanner.From(state);

        ProcessPageViewModel List(Engine engine, string title, string glyph, string about) => new(host, engine, title, glyph, about, KillAsync,
            () =>
            {
                foreach (ProcessPageViewModel page in _lists!)
                    page.Resort();
            });
    }

    public string Title => "TaskKillr" + (_host.Copy == Copy.Dev ? " (dev copy)" : "");

    public IReadOnlyList<PageViewModel> Pages { get; }
    public SettingsPageViewModel Settings { get; }
    public RunnersPanelViewModel Runners { get; }

    /// <summary>The runners panel sits under every list, unless it is turned off.</summary>
    public bool ShowRunners => _host.Settings.Current.ShowRunners && SelectedPage is ProcessPageViewModel;

    private void MakeRoom()
    {
        Runners.MakeRoom = SelectedPage is ProcessPageViewModel { HasSelection: true };
        if (!ShowRunners)
            Runners.HoldOrder = false;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRunners))]
    public partial PageViewModel SelectedPage { get; set; }
    [ObservableProperty] public partial UpdateBanner? Banner { get; private set; }

    /// <summary>How long a successful kill's message stays.</summary>
    public static readonly TimeSpan KillMessageTime = TimeSpan.FromSeconds(8);

    /// <summary>What the last kill did. A success clears itself; a failure stays until it's dismissed or another kill replaces it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KillSucceeded), nameof(KillFailed))]
    public partial KillReport? LastKill { get; private set; }

    public bool KillSucceeded => LastKill is { Succeeded: true };
    public bool KillFailed => LastKill is { Succeeded: false };

    partial void OnLastKillChanged(KillReport? value)
    {
        if (value is { Succeeded: true })
            _ = ClearLaterAsync(value);
    }

    private async Task ClearLaterAsync(KillReport report)
    {
        await Task.Delay(KillMessageTime, _host.Time);
        if (ReferenceEquals(LastKill, report)) // not a newer kill's message
            LastKill = null;
    }

    partial void OnSelectedPageChanged(PageViewModel value)
    {
        // The rail reports no selection while it is being built.
        if (value is not null)
            _host.Settings.Change(s => s with { OpenPage = value.Title });
        MakeRoom();
    }

    /// <summary>How soon the second reading follows the first: processor use is measured between two.</summary>
    public static readonly TimeSpan SecondReading = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Ends the current wait: the window was just opened or focused, or the pace changed. The list can be a minute old
    /// by then, and whoever is looking at it wants it as it is now.
    /// </summary>
    public void RefreshNow() => _pause.Cancel();

    /// <summary>The window was just opened or focused.</summary>
    public void LookedAt()
    {
        RefreshNow();
        Runners.ReadIfOld();
    }

    /// <summary>The Refresh button and F5: every list and the runners, now.</summary>
    [RelayCommand]
    private void Refresh()
    {
        RefreshNow();
        Runners.ReadNow();
    }

    /// <summary>When the lists were last read, so a refresh that changes nothing still shows it happened.</summary>
    [ObservableProperty] public partial string LastRead { get; private set; } = "";

    /// <summary>Reads the processes at the chosen pace for as long as the app runs.</summary>
    /// <param name="wanted">Whether anyone can see the result.</param>
    public async Task RunAsync(Func<bool> wanted, CancellationToken cancellationToken)
    {
        int readings = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            // Made before reading, so asking for a refresh during one isn't missed.
            using var pause = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _pause = pause;
            if (wanted())
            {
                await RefreshAsync();
                readings++;
            }
            TimeSpan wait = readings == 1 ? SecondReading : TimeSpan.FromSeconds(_host.Settings.Current.RefreshSeconds);
            await Task.Delay(wait, _host.Time, pause.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            _pause = new CancellationTokenSource();
        }
    }

    public async Task RefreshAsync()
    {
        if (_reading)
            return;
        _reading = true;
        try
        {
            AppSettings s = _host.Settings.Current;
            var options = new TrackerOptions(s.ShowGames, s.ProjectFolders, s.ExtraPrograms);
            IReadOnlyList<TrackedProcess> tracked = await Task.Run(() =>
                _host.Tracker.Track(_host.Source.Read(), options, Stopwatch.GetElapsedTime(0).Ticks));
            foreach (ProcessPageViewModel page in _lists)
                page.Show(tracked);
            LastRead = $"Updated {_host.Time.GetLocalNow():T}";
        }
        catch (InvalidOperationException error)
        {
            _host.Log.ReadFailed(error); // the next reading tries again
        }
        finally
        {
            _reading = false;
        }
    }

    private async Task KillAsync(ProcessRowViewModel row, bool withChildren)
    {
        row.IsKilling = true;
        try
        {
            KillReport report = await Task.Run(() => _host.Killer.Kill(row.Tracked.Process, withChildren));
            LastKill = report;
            _host.Log.Kill(report.Text, report.Succeeded, report.Elevated);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            LastKill = new KillReport(false, $"Couldn't kill {row.Name} ({row.Id}): {error.Message}", 0, false);
            _host.Log.Kill(LastKill.Text, false, false);
        }
        finally
        {
            row.IsKilling = false;
        }
        await RefreshAsync();
    }

    /// <summary>Says something the user should know about, until it is dismissed.</summary>
    public void Warn(string text) => LastKill = new KillReport(false, text, 0, false);

    [RelayCommand]
    private void DismissKill() => LastKill = null;

    [RelayCommand]
    private void InstallUpdate() => _host.Updates.RestartAndInstall();
}
