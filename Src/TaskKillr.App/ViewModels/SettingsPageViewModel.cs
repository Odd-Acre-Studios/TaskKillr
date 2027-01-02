using CommunityToolkit.Mvvm.ComponentModel;
using TaskKillr.App.Services;
using TaskKillr.Core;
using TaskKillr.Core.Settings;

namespace TaskKillr.App.ViewModels;

/// <summary>The app's settings. Every change saves at once.</summary>
public sealed partial class SettingsPageViewModel : PageViewModel
{
    private const string GearIcon =
        "M12 9a3 3 0 1 0 0 6a3 3 0 1 0 0-6z M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-2.8 1.17V21a2 2 0 1 1-4 0v-.09"
        + "a1.65 1.65 0 0 0-2.9-1.08l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0-1.17-2.8H3a2 2 0 1 1 0-4h.09a1.65 1.65 0 0 0 1.08-2.9l-.06-.06"
        + "a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 2.8-1.17V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 2.8 1.17l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06"
        + "a1.65 1.65 0 0 0 1.17 2.8H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z";

    private readonly AppHost _host;
    private readonly Action _paceChanged;
    private readonly Action _runnersChanged;

    public SettingsPageViewModel(AppHost host, Action paceChanged, Action runnersChanged, MessagesViewModel messages)
        : base("Settings", GearIcon, "How often to look, what to look for, and which version this is. Ctrl+, opens it too.")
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
        ThisApp = new ThisAppViewModel(
            new ThisApp(AppHost.Name, AppHost.Version, host.Copy == Copy.Demo, host.Paths?.Root, host.Paths?.Logs, AppHost.OffersStartWithWindows),
            host.Updates, host.Shell, host.AutoStart, host.Log, messages);
    }

    public IReadOnlyList<int> RefreshChoices => AppSettings.RefreshChoices;

    /// <summary>The last card.</summary>
    public ThisAppViewModel ThisApp { get; }

    [ObservableProperty] public partial int RefreshSeconds { get; set; }
    [ObservableProperty] public partial bool ShowGames { get; set; }
    [ObservableProperty] public partial bool ShowRunners { get; set; }

    /// <summary>One folder per line.</summary>
    [ObservableProperty] public partial string ProjectFolders { get; set; }

    /// <summary>Program names, separated by commas or lines.</summary>
    [ObservableProperty] public partial string ExtraPrograms { get; set; }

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
}
