using Avalonia.Controls;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.Input;
using TaskKillr.Core.Updates;

namespace TaskKillr.App.Services;

/// <summary>An entry of the app's own in the tray menu.</summary>
public sealed record TrayAction(string Text, Action Run);

/// <summary>
/// The icon beside the clock while the app runs. A click shows the window. Its menu: show the window, the app's own actions,
/// updates, quit.
/// </summary>
public sealed class Tray : IDisposable
{
    private readonly TrayIcon _icon;
    private readonly string _name;
    private readonly Action _show;
    private readonly IReadOnlyList<TrayAction> _own;
    private readonly UpdateService _updates;
    private readonly Action _quit;

    public Tray(string name, Action show, IReadOnlyList<TrayAction> own, UpdateService updates, Action quit)
    {
        _name = name;
        _show = show;
        _own = own;
        _updates = updates;
        _quit = quit;
        using Stream picture = AssetLoader.Open(new Uri("avares://TaskKillr/Assets/icon.ico"));
        _icon = new TrayIcon { ToolTipText = name, Icon = new WindowIcon(picture), Menu = BuildMenu(), IsVisible = true };
        _icon.Clicked += (_, _) => show();
        updates.Changed += OnUpdateChanged;
    }

    public NativeMenu Menu => _icon.Menu!;

    private NativeMenu BuildMenu()
    {
        NativeMenu menu = [Item("Show " + _name, _show)];
        foreach (TrayAction action in _own)
            menu.Items.Add(Item(action.Text, action.Run));
        menu.Items.Add(new NativeMenuItemSeparator());
        if (_updates.State.Status == UpdateStatus.Ready)
            menu.Items.Add(Item($"Restart and install {_updates.State.Version}", _updates.RestartAndInstall));
        else if (_updates.State.Status != UpdateStatus.Off)
            menu.Items.Add(Item("Check for updates", () => _ = _updates.CheckAsync(), UpdateText.For(_updates.State).CanCheck));
        menu.Items.Add(Item("Quit", _quit));
        return menu;
    }

    private static NativeMenuItem Item(string text, Action run, bool enabled = true) => new(text) { Command = new RelayCommand(run, () => enabled) };

    private void OnUpdateChanged(UpdateState state) => _icon.Menu = BuildMenu();

    public void Dispose()
    {
        _updates.Changed -= OnUpdateChanged;
        _icon.Dispose();
    }
}
