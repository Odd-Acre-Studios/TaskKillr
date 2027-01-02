using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using TaskKillr.Core.Windows;

namespace TaskKillr.App.Services;

/// <summary>Where a window's place is remembered.</summary>
public interface IWindowMemory
{
    WindowPlacement? Window { get; set; }
}

/// <summary>
/// Brings a window back to where it was: same monitor, same size, maximized if it was. Create it before the window shows. It saves
/// once the window has stopped changing, and when it closes.
/// </summary>
public sealed class WindowKeeper
{
    /// <summary>
    /// While Windows maximizes a window it can tell the new size before the new state. Waiting keeps that size from being taken
    /// for the normal one.
    /// </summary>
    public static readonly TimeSpan SaveAfter = TimeSpan.FromMilliseconds(500);

    private readonly Window _window;
    private readonly IWindowMemory _memory;
    private readonly ITimer _settled;
    private WindowPlacement? _normal;
    private bool _maximized;

    public WindowKeeper(Window window, IWindowMemory memory, TimeProvider time)
    {
        _window = window;
        _memory = memory;
        _settled = time.CreateTimer(_ => Dispatcher.UIThread.Post(Save), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        Restore();
        window.Opened += (_, _) => RememberNormal();
        window.PositionChanged += (_, _) => SaveSoon();
        window.SizeChanged += (_, _) => SaveSoon();
        window.PropertyChanged += (_, change) =>
        {
            if (change.Property == Window.WindowStateProperty)
                SaveSoon();
        };
        window.Closing += (_, _) => Save();
        window.Closed += (_, _) => _settled.Dispose();
    }

    private void Restore()
    {
        if (WindowPlacementRules.Restore(_memory.Window, Screens(), _window.MinWidth, _window.MinHeight) is not { } place)
            return;
        _window.WindowStartupLocation = WindowStartupLocation.Manual;
        _window.Position = new PixelPoint(place.X, place.Y);
        (_window.Width, _window.Height) = (place.Width, place.Height);
        _normal = place with { Maximized = false };
        _maximized = place.Maximized;
        if (place.Maximized)
            _window.WindowState = WindowState.Maximized;
    }

    private void SaveSoon()
    {
        if (_window.IsVisible)
            _settled.Change(SaveAfter, Timeout.InfiniteTimeSpan);
    }

    private void Save()
    {
        if (!_window.IsVisible)
            return;
        RememberNormal();
        bool maximizedNow = _window.WindowState == WindowState.Maximized;
        // Minimized and full screen are not places: what the window was before stays.
        if (_window.WindowState is WindowState.Normal or WindowState.Maximized)
            _maximized = maximizedNow;

        WindowPlacement? place = maximizedNow
            ? WindowPlacementRules.Maximized(_normal, _window.Position.X, _window.Position.Y, Screens(), _window.MinWidth, _window.MinHeight)
            : _normal is null ? null : _normal with { Maximized = _maximized };
        if (place is not null)
            _memory.Window = place;
    }

    private void RememberNormal()
    {
        if (_window.WindowState == WindowState.Normal)
            _normal = new WindowPlacement(_window.Position.X, _window.Position.Y, _window.ClientSize.Width, _window.ClientSize.Height);
    }

    private List<ScreenArea> Screens() => [.. _window.Screens.All.Select(screen => new ScreenArea(
        screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height, screen.Scaling, screen.IsPrimary))];
}
