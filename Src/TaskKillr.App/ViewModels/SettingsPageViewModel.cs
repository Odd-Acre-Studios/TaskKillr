using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskKillr.App.Services;
using TaskKillr.Core;
using TaskKillr.Core.Settings;
using TaskKillr.Core.Updates;

namespace TaskKillr.App.ViewModels;

/// <summary>The app's settings. Every change saves at once.</summary>
public sealed partial class SettingsPageViewModel : PageViewModel
{
    private readonly AppHost _host;
    private readonly Action _paceChanged;
    private readonly Action _runnersChanged;

    public SettingsPageViewModel(AppHost host, Action paceChanged, Action runnersChanged) : base("Settings", "M4 7h9 M19 7h1 M16 4.5v5 M4 17h1 M11 17h9 M8 14.5v5", "How often to look, what to look for, and updates.")
    {
        _host = host;
        _paceChanged = paceChanged;
        _runnersChanged = runnersChanged;
        AppSettings s = host.Settings.Current;
        RefreshSeconds = s.RefreshSeconds;
        ShowGames = s.ShowGames;
        ShowRunners = s.ShowRunners;
        ProjectFolders = string.Join(Environment.NewLine, s.ProjectFolders);
        ExtraPrograms = string.Join(", ", s.ExtraPrograms);
        Update = UpdateText.For(host.Updates.State);
        host.Updates.Changed += state => Update = UpdateText.For(state);
    }

    public IReadOnlyList<int> RefreshChoices => AppSettings.RefreshChoices;

    public string VersionText => "TaskKillr " + AppHost.Version + (_host.Copy == Copy.Dev ? " (dev)" : "");

    public bool CanOpenLogs => _host.Paths is not null;

    [ObservableProperty] public partial int RefreshSeconds { get; set; }
    [ObservableProperty] public partial bool ShowGames { get; set; }
    [ObservableProperty] public partial bool ShowRunners { get; set; }

    /// <summary>One folder per line.</summary>
    [ObservableProperty] public partial string ProjectFolders { get; set; }

    /// <summary>Program names, separated by commas or lines.</summary>
    [ObservableProperty] public partial string ExtraPrograms { get; set; }

    [ObservableProperty] public partial UpdateText Update { get; private set; }

    partial void OnRefreshSecondsChanged(int value)
    {
        _host.Settings.Change(s => s with { RefreshSeconds = value });
        _paceChanged();
    }

    partial void OnShowGamesChanged(bool value) => _host.Settings.Change(s => s with { ShowGames = value });

    partial void OnShowRunnersChanged(bool value)
    {
        _host.Settings.Change(s => s with { ShowRunners = value });
        _runnersChanged();
    }

    partial void OnProjectFoldersChanged(string value) => Save(Split(value, '\n'), s => s.ProjectFolders, (s, list) => s with { ProjectFolders = list });

    partial void OnExtraProgramsChanged(string value) => Save(Split(value, '\n', ','), s => s.ExtraPrograms, (s, list) => s with { ExtraPrograms = list });

    private void Save(string[] list, Func<AppSettings, IReadOnlyList<string>> current, Func<AppSettings, string[], AppSettings> with)
    {
        if (!current(_host.Settings.Current).SequenceEqual(list))
            _host.Settings.Change(s => with(s, list));
    }

    private static string[] Split(string? text, params char[] at) =>
        (text ?? "").Split(at, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    [RelayCommand]
    private Task CheckForUpdatesAsync() => _host.Updates.CheckAsync();

    [RelayCommand]
    private void InstallUpdate() => _host.Updates.RestartAndInstall();

    [RelayCommand]
    private void OpenLogs()
    {
        if (_host.Paths is { } paths)
            _host.Shell.Folder(paths.Logs);
    }
}
