namespace TaskKillr.Core.Runners;

public sealed record Runner(string Name, bool Online, bool Busy, IReadOnlyList<string> Tags)
{
    public bool Takes(Job job) => Online && job.Tags.All(t => Tags.Contains(t, StringComparer.OrdinalIgnoreCase));
}

public enum RunState
{
    Waiting,
    Running,
    Passed,
    Failed,
    Cancelled,
    Skipped,
    NeedsApproval,
}

/// <summary>One job of a run. <paramref name="Runner"/> is empty until one picks it up.</summary>
public sealed record Job(RunState State, string Runner, IReadOnlyList<string> Tags, DateTimeOffset Started);

/// <param name="Repository">Owner and name.</param>
/// <param name="Attempt">Goes up each time it is re-run; the id stays.</param>
public sealed record Run(string Repository, long Id, int Attempt, string Workflow, string Title, string Branch, string Url, RunState State,
    DateTimeOffset Started, DateTimeOffset Updated)
{
    public IReadOnlyList<Job> Jobs { get; init; } = [];

    public string Project => Repository[(Repository.IndexOf('/') + 1)..];

    public bool IsActive => State is RunState.Waiting or RunState.Running;

    /// <summary>With its jobs. A run GitHub calls in progress is waiting if nothing is running and something is queued.</summary>
    public Run With(IReadOnlyList<Job> jobs) => this with
    {
        Jobs = jobs,
        State = State == RunState.Running && jobs.Any(j => j.State == RunState.Waiting) && jobs.All(j => j.State != RunState.Running) ? RunState.Waiting : State,
    };

    /// <summary>The runners it is on, or was on once it has finished.</summary>
    public IReadOnlyList<string> Runners =>
        [.. Jobs.Where(j => j.Runner.Length > 0 && (!IsActive || j.State == RunState.Running)).Select(j => j.Runner).Distinct()];

    /// <summary>How long it has waited, has been running, or took.</summary>
    public TimeSpan Length(DateTimeOffset now)
    {
        // Jobs kept from an earlier attempt started before this one did.
        DateTimeOffset worked = Jobs.Where(j => j.State != RunState.Waiting && j.Started >= Started).Select(j => j.Started).DefaultIfEmpty(Started).Min();
        TimeSpan length = State switch
        {
            RunState.Waiting => now - Started,
            RunState.Running => now - worked,
            _ => Updated - worked,
        };
        return length > TimeSpan.Zero ? length : TimeSpan.Zero;
    }

    /// <summary>What a waiting run is waiting for; null if it isn't waiting.</summary>
    public string? WaitingFor(IReadOnlyList<Runner> runners)
    {
        if (State != RunState.Waiting)
            return null;
        if (Jobs.FirstOrDefault(j => j.State == RunState.Waiting && j.Tags.Count > 0) is not { } job)
            return "Waiting for GitHub to start it";
        string tags = string.Join(", ", RunList.Telling(job.Tags) is { Count: > 0 } telling ? telling : job.Tags);
        if (runners.Any(r => r.Takes(job)))
            return $"Waiting for a free runner with: {tags}";
        return job.Tags.Contains("self-hosted", StringComparer.OrdinalIgnoreCase) ? $"No online runner has all of: {tags}" : $"Waiting for: {tags}";
    }
}

/// <summary>Which runs are listed, and in what order.</summary>
public static class RunList
{
    public const int FinishedKept = 10;
    public static readonly TimeSpan FinishedFor = TimeSpan.FromHours(6);

    /// <summary>Every active run, and the last ten finished ones that ended in the last six hours.</summary>
    public static IReadOnlyList<Run> Pick(IEnumerable<Run> runs, DateTimeOffset now)
    {
        Run[] all = [.. runs];
        return Order([.. all.Where(r => r.IsActive),
            .. all.Where(r => !r.IsActive && now - r.Updated < FinishedFor).OrderByDescending(r => r.Updated).Take(FinishedKept)]);
    }

    /// <summary>Waiting, then running, then finished; the newest first in each.</summary>
    public static IReadOnlyList<Run> Order(IEnumerable<Run> runs) =>
        [.. runs.OrderBy(r => r.State switch { RunState.Waiting => 0, RunState.Running => 1, _ => 2 })
            .ThenByDescending(r => r.IsActive ? r.Started : r.Updated).ThenByDescending(r => r.Id)];

    /// <summary>The tags that tell runners apart: every one of ours is self-hosted, and nearly all are X64.</summary>
    public static IReadOnlyList<string> Telling(IEnumerable<string> tags) =>
        [.. tags.Where(t => !t.Equals("self-hosted", StringComparison.OrdinalIgnoreCase) && !t.Equals("X64", StringComparison.OrdinalIgnoreCase))];
}
