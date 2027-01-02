using System.Collections.Concurrent;

namespace TaskKillr.Core.Runners;

public sealed record RunnerReading(IReadOnlyList<Runner> Runners, IReadOnlyList<Run> Runs);

/// <summary>
/// Reads the runners of every organization the user administers, and those organizations' runs. GitHub allows 5,000
/// requests an hour and lists runs only per repository, so quiet repositories are read less often and a finished run's
/// jobs only once.
/// </summary>
public sealed class RunnerWatch(IGitHub gitHub, TimeProvider time)
{
    /// <summary>A repository pushed to or run within this is read every time.</summary>
    public static readonly TimeSpan Busy = TimeSpan.FromDays(7);

    /// <summary>How often quiet repositories, and the organizations themselves, are read.</summary>
    public static readonly TimeSpan Slowly = TimeSpan.FromMinutes(10);

    private const int PageSize = 100;
    private const int AtOnce = 6;

    private readonly Dictionary<string, (DateTimeOffset Read, IReadOnlyList<Run> Runs)> _runs = [];
    private readonly Dictionary<(long Run, int Attempt), IReadOnlyList<Job>> _jobs = [];
    private IReadOnlyList<string> _organizations = [];
    private DateTimeOffset _organizationsRead = DateTimeOffset.MinValue;

    /// <summary>Forgets everything: someone else may have signed in.</summary>
    public void Reset()
    {
        _runs.Clear();
        _jobs.Clear();
        _organizationsRead = DateTimeOffset.MinValue;
    }

    /// <summary>One reading. Only one at a time.</summary>
    public async Task<RunnerReading> ReadAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = time.GetUtcNow();
        IReadOnlyList<Runner> runners = await ReadRunnersAsync(now, cancellationToken).ConfigureAwait(false);

        List<(string Name, DateTimeOffset Pushed, bool Archived)> repositories = new List<(string Name, DateTimeOffset Pushed, bool Archived)>();
        foreach (string organization in _organizations)
            repositories.AddRange((await PagesAsync($"orgs/{organization}/repos?sort=pushed", GitHubJson.Repositories, cancellationToken).ConfigureAwait(false)).Where(r => !r.Archived));
        foreach (string gone in _runs.Keys.Except(repositories.Select(r => r.Name)).ToArray())
            _runs.Remove(gone);

        string[] due = [.. repositories.Where(r => now - r.Pushed < Busy || IsDue(r.Name, now)).Select(r => r.Name)];
        foreach ((string repository, IReadOnlyList<Run>? runs) in await EachAsync(due, async repository =>
            await UnlessRefusedAsync(async () => GitHubJson.Runs(repository,
                await gitHub.GetAsync($"repos/{repository}/actions/runs?per_page=30", cancellationToken).ConfigureAwait(false))).ConfigureAwait(false)).ConfigureAwait(false))
        {
            _runs[repository] = (now, runs ?? []);
        }

        IReadOnlyList<Run> picked = RunList.Pick(_runs.Values.SelectMany(r => r.Runs), now);
        Run[] unknown = [.. picked.Where(r => r.IsActive || !_jobs.ContainsKey((r.Id, r.Attempt)))];
        Dictionary<long, IReadOnlyList<Job>> jobs = (await EachAsync(unknown, async run => await UnlessRefusedAsync(async () => GitHubJson.Jobs(
                await gitHub.GetAsync($"repos/{run.Repository}/actions/runs/{run.Id}/jobs?per_page={PageSize}", cancellationToken).ConfigureAwait(false)))
            .ConfigureAwait(false)).ConfigureAwait(false)).ToDictionary(j => j.Key.Id, j => j.Value ?? []);

        foreach ((long, int) old in _jobs.Keys.Except(picked.Select(r => (r.Id, r.Attempt))).ToArray())
            _jobs.Remove(old);
        foreach (Run run in unknown.Where(r => !r.IsActive))
            _jobs[(run.Id, run.Attempt)] = jobs[run.Id];

        return new RunnerReading(runners, RunList.Order(picked.Select(r => r.With(jobs.TryGetValue(r.Id, out IReadOnlyList<Job>? read) ? read : _jobs[(r.Id, r.Attempt)]))));
    }

    private bool IsDue(string repository, DateTimeOffset now) =>
        !_runs.TryGetValue(repository, out (DateTimeOffset Read, IReadOnlyList<Run> Runs) last)
        || now - last.Read >= Slowly
        || last.Runs.Any(r => r.IsActive || now - r.Updated < Busy);

    private async Task<IReadOnlyList<Runner>> ReadRunnersAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        bool all = now - _organizationsRead >= Slowly;
        IReadOnlyList<string> organizations = all
            ? await UnlessRefusedAsync(() => PagesAsync("user/memberships/orgs?state=active", GitHubJson.Organizations, cancellationToken, countOf: GitHubJson.Count)).ConfigureAwait(false)
                ?? throw new GitHubException(GitHubProblem.NeedsPermission, "GitHub won't list the organizations.")
            : _organizations;
        (string Key, IReadOnlyList<Runner>? Value)[] read = [.. await EachAsync(organizations, async organization =>
            await UnlessRefusedAsync(() => PagesAsync($"orgs/{organization}/actions/runners?", GitHubJson.Runners, cancellationToken)).ConfigureAwait(false)).ConfigureAwait(false)];
        // One organization can have its own reasons to refuse; all of them refusing means the permission is missing.
        if (read.Length > 0 && read.All(r => r.Value is null))
            throw new GitHubException(GitHubProblem.NeedsPermission, "GitHub won't list the runners.");
        if (all)
        {
            _organizations = [.. read.Where(r => r.Value is { Count: > 0 }).Select(r => r.Key)];
            _organizationsRead = now;
        }
        return [.. read.SelectMany(r => r.Value ?? []).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)];
    }

    private async Task<IReadOnlyList<T>> PagesAsync<T>(string path, Func<string, IReadOnlyList<T>> parse, CancellationToken cancellationToken, Func<string, int>? countOf = null)
    {
        List<T> items = new List<T>();
        for (int page = 1; ; page++)
        {
            string json = await gitHub.GetAsync($"{path}{(path.EndsWith('?') ? "" : "&")}per_page={PageSize}&page={page}", cancellationToken).ConfigureAwait(false);
            IReadOnlyList<T> read = parse(json);
            items.AddRange(read);
            if ((countOf?.Invoke(json) ?? read.Count) < PageSize)
                return items;
        }
    }

    private static async Task<T?> UnlessRefusedAsync<T>(Func<Task<T>> read) where T : class
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (GitHubException error) when (error.Problem == GitHubProblem.Refused)
        {
            return null;
        }
    }

    private static async Task<IReadOnlyCollection<(TItem Key, TResult Value)>> EachAsync<TItem, TResult>(IReadOnlyList<TItem> items, Func<TItem, Task<TResult>> read)
    {
        ConcurrentBag<(TItem, TResult)> results = new ConcurrentBag<(TItem, TResult)>();
        using SemaphoreSlim gate = new SemaphoreSlim(AtOnce);
        await Task.WhenAll(items.Select(async item =>
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                results.Add((item, await read(item).ConfigureAwait(false)));
            }
            finally
            {
                gate.Release();
            }
        })).ConfigureAwait(false);
        return results;
    }
}
