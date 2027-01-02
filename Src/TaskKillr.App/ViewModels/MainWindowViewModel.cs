using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskKillr.App.Services;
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
        Messages = new MessagesViewModel(host.Time);
        Runners = new RunnersPanelViewModel(host, Messages.Error, () =>
        {
            if (Page is ProcessPageViewModel page)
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
        }, Messages);
        Page = Pages.Append(Settings).FirstOrDefault(page => page.Title == host.Settings.Current.OpenPage) ?? Pages[0];
        Page.IsOpen = true;
        host.Updates.Changed += _ =>
        {
            OnPropertyChanged(nameof(IsUpdateReady));
            OnPropertyChanged(nameof(VersionText));
            OnPropertyChanged(nameof(VersionTip));
            ClickVersionCommand.NotifyCanExecuteChanged();
        };

        ProcessPageViewModel List(Engine engine, string title, string icon, string tip) => new(host, engine, title, icon, tip, KillAsync,
            () =>
            {
                foreach (ProcessPageViewModel page in _lists!)
                    page.Resort();
            }) { HasDivider = engine == Engine.Global };
    }

    public string Title => _host.Title;
    public string Name => AppHost.Name;

    /// <summary>The version in the rail turns into the update button once an update is ready.</summary>
    public bool IsUpdateReady => _host.Updates.State.Status == UpdateStatus.Ready;

    public string VersionText => IsUpdateReady ? "Restart and install" : "Version " + AppHost.Version;

    public string VersionTip => IsUpdateReady
        ? $"Version {_host.Updates.State.Version} is ready. The app saves everything, closes, and comes back as the new version. If you leave it, it installs when you quit."
        : CanClickVersion ? "Opens the app's page on GitHub, with its source code and what changed in each version." : "Only released copies know their page on GitHub.";

    /// <summary>The rail's pages from the top. Settings sits apart, at the bottom.</summary>
    public IReadOnlyList<PageViewModel> Pages => _lists;

    public MessagesViewModel Messages { get; }
    public SettingsPageViewModel Settings { get; }
    public RunnersPanelViewModel Runners { get; }

    /// <summary>The runners panel sits under every list, unless it is turned off.</summary>
    public bool ShowRunners => _host.Settings.Current.ShowRunners && Page is ProcessPageViewModel;

    private void MakeRoom()
    {
        Runners.MakeRoom = Page is ProcessPageViewModel { HasSelection: true };
        if (!ShowRunners)
            Runners.HoldOrder = false;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRunners))]
    public partial PageViewModel Page { get; private set; }

    [RelayCommand]
    private void Open(PageViewModel page)
    {
        Page.IsOpen = false;
        Page = page;
        Page.IsOpen = true;
        _host.Settings.Change(s => s with { OpenPage = page.Title });
        MakeRoom();
    }

    private bool CanClickVersion => IsUpdateReady || AppHost.RepositoryUrl.Length > 0;

    [RelayCommand(CanExecute = nameof(CanClickVersion))]
    private void ClickVersion()
    {
        if (IsUpdateReady)
            _host.Updates.RestartAndInstall();
        else
            _host.Shell.GitHub(AppHost.RepositoryUrl);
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
            using CancellationTokenSource pause = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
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
            TrackerOptions options = new TrackerOptions(s.ShowGames, s.ProjectFolders, s.ExtraPrograms);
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
            if (report.Succeeded)
                Messages.Success(report.Text);
            else
                Messages.Error(report.Text);
            _host.Log.Kill(report.Text, report.Succeeded, report.Elevated);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            string text = $"Couldn't kill {row.Name} ({row.Id}): {error.Message}";
            Messages.Error(text);
            _host.Log.Kill(text, false, false);
        }
        finally
        {
            row.IsKilling = false;
        }
        await RefreshAsync();
    }
}
