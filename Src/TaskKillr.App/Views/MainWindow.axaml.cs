using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using TaskKillr.App.Services;
using TaskKillr.Core.Settings;

namespace TaskKillr.App.Views;

/// <summary>The window. It comes back where it was: same monitor, same size, maximized if it was.</summary>
public sealed partial class MainWindow : Window
{
    /// <summary>A move or resize is saved once it has stopped for this long (one save per drag).</summary>
    public static readonly TimeSpan SaveAfter = TimeSpan.FromMilliseconds(500);

    private WindowPlacement? _lastNormal;
    private bool _placing;
    private int _moves;

    public MainWindow()
    {
        InitializeComponent();
        Opened += (_, _) => RestorePlacement();
        PositionChanged += (_, _) => Moved();
        SizeChanged += (_, _) => Moved();
        Closing += (_, _) => SavePlacement();
    }

    /// <summary>Where the placement is read and saved; null means it isn't remembered.</summary>
    public AppHost? Host { get; set; }

    public void RestorePlacement()
    {
        if (Host is not { } host || WindowPlacementRules.Restore(host.Settings.Current.Window, Areas(), MinWidth, MinHeight) is not { } place)
            return;
        _placing = true;
        try
        {
            Position = new PixelPoint(place.X, place.Y);
            (Width, Height) = (place.Width, place.Height);
            _lastNormal = place with { Maximized = false };
            if (place.Maximized)
                WindowState = WindowState.Maximized;
        }
        finally
        {
            Dispatcher.UIThread.Post(() => _placing = false, DispatcherPriority.Background);
        }
    }

    public void SavePlacement()
    {
        if (Host is not { } host || _placing)
            return;
        WindowPlacement? place = WindowState switch
        {
            WindowState.Normal => _lastNormal = new WindowPlacement(Position.X, Position.Y, Math.Round(ClientSize.Width), Math.Round(ClientSize.Height)),
            // On whichever monitor it's maximized on now, which may not be the one its normal bounds were on.
            WindowState.Maximized => WindowPlacementRules.Maximized(_lastNormal, Position.X, Position.Y, Areas(), MinWidth, MinHeight),
            _ => null, // minimized: keep what's saved
        };
        if (place is not null)
            host.Settings.Change(s => s with { Window = place });
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty)
            Moved();
    }

    private void Moved()
    {
        if (!_placing && IsVisible)
            _ = SaveLaterAsync(++_moves);
    }

    private async Task SaveLaterAsync(int move)
    {
        await Task.Delay(SaveAfter);
        if (move == _moves && IsVisible)
            SavePlacement();
    }

    private IReadOnlyList<ScreenArea> Areas() =>
        [.. Screens.All.Select(s => new ScreenArea(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height, s.Scaling, s.IsPrimary))];
}
