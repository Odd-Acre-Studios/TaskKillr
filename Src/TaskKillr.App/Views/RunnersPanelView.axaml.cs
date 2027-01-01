using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using TaskKillr.App.ViewModels;

namespace TaskKillr.App.Views;

/// <summary>GitHub's runners and runs. Rows keep still while the pointer is over them (see <see cref="RunnersPanelViewModel.HoldOrder"/>).</summary>
public sealed partial class RunnersPanelView : UserControl
{
    public RunnersPanelView()
    {
        InitializeComponent();
        RunList.PointerEntered += (_, _) => Hold(true);
        RunList.PointerExited += (_, _) => Hold(false);
        RunList.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && e.Source is not Button && RunList.SelectedItem is RunRowViewModel row)
            {
                Model?.OpenRunCommand.Execute(row);
                e.Handled = true;
            }
        };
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
