namespace TaskKillr.Core.Runners;

public enum GitHubProblem
{
    NotInstalled,
    SignedOut,

    /// <summary>Signed in, but without the permission that lists an organization's runners.</summary>
    NeedsPermission,

    /// <summary>GitHub wouldn't show this one thing (a 403 or 404).</summary>
    Refused,

    /// <summary>No answer, or one that makes no sense. Worth trying again.</summary>
    Unreachable,
}

public sealed class GitHubException(GitHubProblem problem, string message) : Exception(message)
{
    public GitHubProblem Problem { get; } = problem;
}

public enum RunAction
{
    Cancel,
    RerunFailed,
    RerunAll,
}

/// <summary>GitHub, as the signed-in user sees it. Everything throws <see cref="GitHubException"/> when it can't.</summary>
public interface IGitHub
{
    /// <summary>The JSON at an API path.</summary>
    Task<string> GetAsync(string path, CancellationToken cancellationToken);

    Task ActAsync(RunAction action, string repository, long run, CancellationToken cancellationToken);

    /// <summary>Signs in through the browser and waits until that is done.</summary>
    /// <param name="addPermission">Already signed in: only ask for the missing permission.</param>
    /// <param name="showCode">Given the code to type in the browser. May be called from any thread.</param>
    Task SignInAsync(bool addPermission, Action<string> showCode, CancellationToken cancellationToken);

    /// <summary>Shows a GitHub page in the browser.</summary>
    void Open(string url);
}
