using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using TaskKillr.App.ViewModels;
using TaskKillr.Core.Settings;

namespace TaskKillr.App.Views;

/// <summary>GitHub's runners and runs. Rows keep still while the pointer is over them (see <see cref="RunnersPanelViewModel.HoldOrder"/>).</summary>
public sealed partial class RunnersPanelView : UserControl
{
    public RunnersPanelView()
    {
        InitializeComponent();
        RunList.PointerEntered += (_, _) => Hold(true);
        RunList.PointerExited += (_, _) => Hold(false);
        TopEdge.DragDelta += (_, e) => Resize(_size.WithHeight(Fit(_size).Height - e.Vector.Y));
        MiddleEdge.DragDelta += (_, e) => Resize(_size.WithWidth(Fit(_size).Width + e.Vector.X));
        TopEdge.DragCompleted += (_, _) => Save();
        MiddleEdge.DragCompleted += (_, _) => Save();
        TopEdge.DoubleTapped += (_, _) => { Resize(_size.WithHeight(AppSettings.Default.RunnersHeight)); Save(); };
        MiddleEdge.DoubleTapped += (_, _) => { Resize(_size.WithWidth(AppSettings.Default.RunnersWidth)); Save(); };
        DataContextChanged += (_, _) => Resize(Model?.ListSize ?? _size);
        RunList.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && e.Source is not Button && RunList.SelectedItem is RunRowViewModel row)
            {
                Model?.OpenRunCommand.Execute(row);
                e.Handled = true;
            }
        };
    }

    // Three runs' height and a runner's name; above and beside them, room for a few processes, and for a run with its project and runners.
    private static readonly Size Smallest = new(180, 96);
    private const double RestOfWindow = 346;
    private const double RunsNeed = 440;

    private Size _size = new(AppSettings.Default.RunnersWidth, AppSettings.Default.RunnersHeight);
    private TopLevel? _window;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this);
        if (_window is not null)
            _window.SizeChanged += WindowResized;
        Resize(_size);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_window is not null)
            _window.SizeChanged -= WindowResized;
        _window = null;
    }

    // A small window only squeezes what shows: the chosen size comes back with the room for it.
    private void WindowResized(object? sender, SizeChangedEventArgs e) => Resize(_size);

    private void Resize(Size size)
    {
        _size = new Size(Math.Max(size.Width, Smallest.Width), Math.Max(size.Height, Smallest.Height));
        Size fits = Fit(_size);
        RunnersLists.ColumnDefinitions[0].Width = new GridLength(fits.Width);
        RunnersLists.RowDefinitions[1].Height = new GridLength(fits.Height);
    }

    private Size Fit(Size size) => _window is not { ClientSize: { Width: > 0, Height: > 0 } window } ? size : new Size(
        Math.Clamp(size.Width, Smallest.Width, Math.Max(Smallest.Width, window.Width - 270 - RunsNeed)),
        Math.Clamp(size.Height, Smallest.Height, Math.Max(Smallest.Height, window.Height - RestOfWindow)));

    private void Save()
    {
        // Dragging past the limit doesn't count.
        _size = Fit(_size);
        if (Model is { } panel)
            panel.ListSize = _size;
    }

    private RunnersPanelViewModel? Model => DataContext as RunnersPanelViewModel;

    private void Hold(bool hold)
    {
        if (Model is { } panel)
            panel.HoldOrder = hold;
    }

    private static RunRowViewModel? Row(object? sender) => (sender as Control)?.DataContext as RunRowViewModel;

    private void RunTapped(object? sender, TappedEventArgs e)
    {
        // A click on the row's own button, even a disabled one, isn't a click on the row.
        if (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) is null)
            Model?.OpenRunCommand.Execute(Row(sender));
    }

    private void OpenClicked(object? sender, RoutedEventArgs e) => Model?.OpenRunCommand.Execute(Row(sender));

    private void ActClicked(object? sender, RoutedEventArgs e) => Model?.ActCommand.Execute(Row(sender));

    private void RerunAllClicked(object? sender, RoutedEventArgs e) => Model?.RerunAllCommand.Execute(Row(sender));

    private async void CopyLinkClicked(object? sender, RoutedEventArgs e) => await CopyAsync(Row(sender)?.Run.Url);

    private async void CopyCodeClicked(object? sender, RoutedEventArgs e) => await CopyAsync(Model?.Code);

    private async Task CopyAsync(string? text)
    {
        if (text is null || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;
        try
        {
            await clipboard.SetTextAsync(text);
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or TimeoutException)
        {
            // another program has the clipboard open
        }
    }
}
