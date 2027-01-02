namespace TaskKillr.Core;

/// <summary>Keeps the app to one running copy for each person signed in.</summary>
public interface ISingleInstance : IDisposable
{
    /// <summary>True when this is the first copy. Call it once, from the thread that later disposes this.</summary>
    bool TryBecomeFirst();

    /// <summary>Asks the first copy to show its window.</summary>
    void ShowFirst();

    /// <summary>Calls back, from any thread, each time another copy asked for the window.</summary>
    Task ListenAsync(Action show, CancellationToken cancellationToken);
}
