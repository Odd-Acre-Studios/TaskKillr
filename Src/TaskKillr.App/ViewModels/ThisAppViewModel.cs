using System.ComponentModel;
using System.Security;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskKillr.Core;
using TaskKillr.Core.Diagnostics;
using TaskKillr.Core.Updates;

namespace TaskKillr.App.ViewModels;

/// <summary>What the "This app" card says about the app.</summary>
/// <param name="DataFolder">Null when this copy keeps nothing, as the demo does.</param>
/// <param name="OffersStartWithWindows">Whether the card has that switch. It only works for an installed copy.</param>
public sealed record ThisApp(string Name, string Version, bool IsDemo, string? DataFolder, string? LogFolder, bool OffersStartWithWindows);

/// <summary>The "This app" card: the version, updates, and the app's folders.</summary>
public sealed partial class ThisAppViewModel : ObservableObject
{
    private readonly ThisApp _app;
    private readonly UpdateService _updates;
    private readonly IShellOpen _shell;
    private readonly IAutoStart? _autoStart;
    private readonly DiagLog _log;
    private readonly MessagesViewModel _messages;
    private bool? _refused;

    public ThisAppViewModel(ThisApp app, UpdateService updates, IShellOpen shell, IAutoStart? autoStart, DiagLog log, MessagesViewModel messages)
    {
        _app = app;
        _updates = updates;
        _shell = shell;
        _autoStart = autoStart;
        _log = log;
        _messages = messages;
        updates.Changed += _ => OnUpdateChanged();
    }

    public string VersionText => $"{_app.Name} {_app.Version}";

    public UpdateText Update => _app.IsDemo ? new UpdateText("This is the demo. It doesn't update, and it keeps nothing.") : UpdateText.For(_updates.State);

    public bool CanCheck => Update.CanCheck;
    public bool CanInstall => Update.CanInstall;
    public bool HasLogFolder => _app.LogFolder is not null;
    public bool HasDataFolder => _app.DataFolder is not null;

    public bool OffersStartWithWindows => _app.OffersStartWithWindows;
    public bool CanStartWithWindows => _autoStart is not null;

    public string StartWithWindowsHelp => _autoStart switch
    {
        null => "Only an installed copy can start with Windows.",
        { IsOn: true, IsBlockedByWindows: true } => "Windows has this turned off. Turn it on in Task Manager, under Startup apps.",
        _ => $"Opens {_app.Name} when you sign in to this PC.",
    };

    public bool StartWithWindows
    {
        get => _refused ?? _autoStart?.IsOn ?? false;
        set
        {
            try
            {
                _autoStart?.Turn(value);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException)
            {
                _log.StartWithWindowsFailed(error);
                _messages.Error($"Start with Windows couldn't be changed: {error.Message}");
                Dispatcher.UIThread.Post(() => PutSwitchBack(value));
            }
            OnPropertyChanged(nameof(StartWithWindowsHelp));
        }
    }

    /// <summary>A two-way binding skips a value it was given before, so "off" alone would not move the switch back.</summary>
    private void PutSwitchBack(bool refused)
    {
        _refused = refused;
        OnPropertyChanged(nameof(StartWithWindows));
        _refused = null;
        OnPropertyChanged(nameof(StartWithWindows));
    }

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private Task CheckForUpdates() => _updates.CheckAsync();

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private void RestartAndInstall() => _updates.RestartAndInstall();

    [RelayCommand(CanExecute = nameof(HasLogFolder))]
    private void OpenLogs() => OpenFolder("log folder", _app.LogFolder!);

    [RelayCommand(CanExecute = nameof(HasDataFolder))]
    private void OpenSettingsFolder() => OpenFolder("settings folder", _app.DataFolder!);

    private void OpenFolder(string name, string folder)
    {
        try
        {
            _shell.Folder(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            _log.FolderNotOpened(error);
            _messages.Error($"The {name} couldn't be opened: {error.Message}");
        }
    }

    private void OnUpdateChanged()
    {
        OnPropertyChanged(nameof(Update));
        OnPropertyChanged(nameof(CanInstall));
        CheckForUpdatesCommand.NotifyCanExecuteChanged();
        RestartAndInstallCommand.NotifyCanExecuteChanged();
    }
}
