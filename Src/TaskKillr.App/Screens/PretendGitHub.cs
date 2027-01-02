using System.Text.Json;
using TaskKillr.Core.Runners;

namespace TaskKillr.App.Screens;

/// <summary>GitHub with a made-up organization that has three runners. Change <see cref="Runs"/> or <see cref="Problem"/> between readings.</summary>
internal sealed class PretendGitHub(DateTimeOffset now) : IGitHub
{
    public sealed record PretendRun(long Id, string Project, string Workflow, string State, string Runner, int MinutesAgo, int Took = 0, int Attempt = 1);

    public PretendGitHub() : this(PretendMachine.Now)
    {
    }

    public List<PretendRun> Runs { get; } =
    [
        new(1, "wilderness", "Release", "queued", "", 1),
        new(2, "runes", "Server image", "in_progress", "charlie", 2),
        new(3, "starfall", "CI", "in_progress", "alpha", 6),
        new(4, "burrow", "CI", "failure", "bravo+alpha+charlie", 23, 11),
        new(5, "starfall", "CI", "success", "bravo", 40, 9),
        new(6, "emberlight", "CI", "success", "GitHub Actions 3", 64, 14),
        new(7, "burrow", "Nightly", "cancelled", "alpha", 90, 3),
    ];

    public GitHubProblem? Problem { get; set; }
    public GitHubException? Refusal { get; set; }
    public List<(RunAction Action, string Repository, long Run)> Acted { get; } = [];
    public List<string> Opened { get; } = [];
    public TaskCompletionSource SignIn { get; } = new();
    public bool? AskedForPermission { get; private set; }
    public int Readings { get; private set; }

    /// <summary>When set, GitHub takes forever to answer.</summary>
    public bool IsSilent { get; init; }

    public bool HasRunners { get; init; } = true;

    public Task<string> GetAsync(string path, CancellationToken cancellationToken)
    {
        if (IsSilent)
            return new TaskCompletionSource<string>().Task.WaitAsync(cancellationToken);
        if (Problem is { } problem)
            throw new GitHubException(problem == GitHubProblem.NeedsPermission ? GitHubProblem.Refused : problem, "no");
        lock (Runs)
        {
            object answer;
            if (path.StartsWith("user/memberships"))
            {
                answer = new[] { new { role = "admin", organization = new { login = "acme" } } };
            }
            else if (path.Contains("/actions/runners"))
            {
                Readings++;
                answer = new { runners = HasRunners ? new[] { Runner("alpha", true, "Windows", "unreal", "unity", "godot"), Runner("bravo", false, "Windows", "unity", "godot"), Runner("charlie", true, "Linux", "docker", "a-long-custom-tag", "another-one") } : [] };
            }
            else if (path.StartsWith("orgs/"))
            {
                answer = Runs.Select(r => r.Project).Distinct().Select(p => new { full_name = "acme/" + p, pushed_at = now, archived = false });
            }
            else if (path.EndsWith("jobs?per_page=100"))
            {
                PretendRun run = Runs.Single(r => path.Contains($"/runs/{r.Id}/"));
                answer = new { jobs = run.Runner.Split('+').Select(runner => new { status = Status(run), conclusion = Conclusion(run), runner_name = runner, labels = new[] { "self-hosted", "unreal" }, started_at = now.AddMinutes(-run.MinutesAgo) }) };
            }
            else
            {
                answer = new
                {
                    workflow_runs = Runs.Where(r => path.StartsWith($"repos/acme/{r.Project}/")).Select(r => new
                    {
                        id = r.Id, run_attempt = r.Attempt, name = r.Workflow, display_title = "Make the thing work", head_branch = "main", html_url = $"https://github.com/acme/{r.Project}/actions/runs/{r.Id}",
                        status = Status(r), conclusion = Conclusion(r), run_started_at = now.AddMinutes(-r.MinutesAgo), updated_at = now.AddMinutes(-r.MinutesAgo + r.Took),
                    }),
                };
            }
            return Task.FromResult(JsonSerializer.Serialize(answer));
        }
    }

    public void Change(long id, Func<PretendRun, PretendRun> change)
    {
        lock (Runs)
            Runs[Runs.FindIndex(r => r.Id == id)] = change(Runs.Single(r => r.Id == id));
    }

    private static string Status(PretendRun run) => run.State is "queued" or "in_progress" ? run.State : "completed";

    private static string? Conclusion(PretendRun run) => run.State is "queued" or "in_progress" ? null : run.State;

    private static object Runner(string name, bool busy, params string[] tags) =>
        new { name, status = "online", busy, labels = new[] { "self-hosted", "X64" }.Concat(tags).Select(t => new { name = t }) };

    public Task ActAsync(RunAction action, string repository, long run, CancellationToken cancellationToken)
    {
        if (Refusal is not null)
            throw Refusal;
        Acted.Add((action, repository, run));
        return Task.CompletedTask;
    }

    public Task SignInAsync(bool addPermission, Action<string> showCode, CancellationToken cancellationToken)
    {
        AskedForPermission = addPermission;
        showCode("AB12-CD34");
        return SignIn.Task.WaitAsync(cancellationToken);
    }

    public void Open(string url) => Opened.Add(url);
}
