namespace TaskKillr.Core;

/// <summary>Whether the app opens when the user signs in. Windows keeps the answer, so the app has no setting of its own for it.</summary>
public interface IAutoStart
{
    bool IsOn { get; }

    /// <summary>Turned off in Task Manager or Windows' settings. Windows then ignores what the app asks for.</summary>
    bool IsBlockedByWindows { get; }

    void Turn(bool on);
}
