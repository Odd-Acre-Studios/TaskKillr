using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using TaskKillr.App.ViewModels;
using TaskKillr.Platform;

namespace TaskKillr.App.Views;

/// <summary>One engine's list. Rows keep still while the pointer is over them (see <see cref="ProcessPageViewModel.HoldOrder"/>).</summary>
public sealed partial class ProcessPageView : UserControl
{
    private ProcessPageViewModel? _page;

    public ProcessPageView()
    {
        InitializeComponent();
        List.PointerEntered += (_, _) => Hold(true);
        List.PointerExited += (_, _) => Hold(false);
        List.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Delete && Model?.Selected is { } row)
            {
                Model.KillCommand.Execute(row);
                e.Handled = true;
            }
        };
        DataContextChanged += (_, _) =>
        {
            Hold(false);
            _page = Model;
        };
        // Leaving the page isn't always a pointer exit.
        DetachedFromVisualTree += (_, _) => Hold(false);
    }

    private ProcessPageViewModel? Model => DataContext as ProcessPageViewModel;

    private void Hold(bool hold)
    {
        if ((Model ?? _page) is { } page)
            page.HoldOrder = hold;
    }

    private static ProcessRowViewModel? Row(object? sender) => (sender as Control)?.DataContext as ProcessRowViewModel;

    private void KillClicked(object? sender, RoutedEventArgs e) => Model?.KillCommand.Execute(Row(sender));

    private void KillOnlyClicked(object? sender, RoutedEventArgs e) => Model?.KillOnlyCommand.Execute(Row(sender));

    private void RevealClicked(object? sender, RoutedEventArgs e)
    {
        if (Row(sender)?.Path is { } path)
            ShellOpen.Reveal(path);
    }

    private async void CopyClicked(object? sender, RoutedEventArgs e) => await CopyAsync(Row(sender));

    private async void CopySelectedClicked(object? sender, RoutedEventArgs e)
    {
        if (!await CopyAsync(Model?.Selected))
            return;
        CopyButton.Content = "Copied";
        await Task.Delay(1500);
        CopyButton.Content = "Copy details for an agent";
    }

    private async Task<bool> CopyAsync(ProcessRowViewModel? row)
    {
        if (row is null || Model is not { } page || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return false;
        try
        {
            await clipboard.SetTextAsync(page.Describe(row));
            return true;
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or TimeoutException)
        {
            return false; // another program has the clipboard open
        }
    }
}
