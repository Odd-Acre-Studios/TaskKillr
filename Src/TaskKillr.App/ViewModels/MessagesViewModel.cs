using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;

namespace TaskKillr.App.ViewModels;

public enum MessageTone
{
    Success,
    Warning,
    Error,
}

/// <summary>One line of the message bar.</summary>
public sealed record Message(MessageTone Tone, string Text)
{
    public bool IsSuccess => Tone == MessageTone.Success;
    public bool IsWarning => Tone == MessageTone.Warning;
    public bool IsError => Tone == MessageTone.Error;
}

/// <summary>
/// The message bar at the top of the window. A success clears by itself; a warning or an error stays until it is dismissed.
/// </summary>
public sealed partial class MessagesViewModel(TimeProvider time) : IDisposable
{
    public static readonly TimeSpan SuccessStays = TimeSpan.FromSeconds(8);

    private ITimer? _clear;

    /// <summary>What is on screen, newest first.</summary>
    public ObservableCollection<Message> Shown { get; } = [];

    /// <summary>Says something worked. It takes the place of the last success.</summary>
    public void Success(string text)
    {
        _clear?.Dispose();
        foreach (Message old in Shown.Where(message => message.IsSuccess).ToList())
            Shown.Remove(old);
        Message added = new(MessageTone.Success, text);
        Shown.Insert(0, added);
        _clear = time.CreateTimer(_ => Dispatcher.UIThread.Post(() => Shown.Remove(added)), null, SuccessStays, Timeout.InfiniteTimeSpan);
    }

    public void Warning(string text) => ShowUntilDismissed(new Message(MessageTone.Warning, text));

    public void Error(string text) => ShowUntilDismissed(new Message(MessageTone.Error, text));

    [RelayCommand]
    private void Dismiss(Message message) => Shown.Remove(message);

    /// <summary>The same problem twice is shown once.</summary>
    private void ShowUntilDismissed(Message message)
    {
        Shown.Remove(message);
        Shown.Insert(0, message);
    }

    public void Dispose() => _clear?.Dispose();
}
