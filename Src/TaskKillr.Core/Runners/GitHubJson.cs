using System.Text.Json;

namespace TaskKillr.Core.Runners;

/// <summary>Reads the parts of GitHub's answers TaskKillr uses.</summary>
public static class GitHubJson
{
    /// <summary>The organizations the user administers.</summary>
    public static IReadOnlyList<string> Organizations(string json) => Read(json, root =>
        root.EnumerateArray().Where(m => Text(m, "role") == "admin").Select(m => Text(m.GetProperty("organization"), "login")));

    /// <summary>How many items a list has, before any are left out.</summary>
    public static int Count(string json) => Read(json, root => root.EnumerateArray().Select(_ => 0)).Count;

    public static IReadOnlyList<Runner> Runners(string json) => Read(json, root =>
        root.GetProperty("runners").EnumerateArray().Select(r => new Runner(Text(r, "name"), Text(r, "status") == "online", r.GetProperty("busy").GetBoolean(),
            [.. r.GetProperty("labels").EnumerateArray().Select(l => Text(l, "name"))])));

    /// <summary>An organization's repositories and when each was last pushed to. Archived ones have <c>Archived</c> set.</summary>
    public static IReadOnlyList<(string Name, DateTimeOffset Pushed, bool Archived)> Repositories(string json) => Read(json, root =>
        root.EnumerateArray().Select(r => (Text(r, "full_name"), Time(r, "pushed_at"), r.GetProperty("archived").GetBoolean())));

    public static IReadOnlyList<Run> Runs(string repository, string json) => Read(json, root =>
        root.GetProperty("workflow_runs").EnumerateArray().Select(r => new Run(repository, r.GetProperty("id").GetInt64(), r.GetProperty("run_attempt").GetInt32(),
            Text(r, "name"), Text(r, "display_title"), Text(r, "head_branch"), Text(r, "html_url"), State(r), Time(r, "run_started_at"), Time(r, "updated_at"))));

    public static IReadOnlyList<Job> Jobs(string json) => Read(json, root =>
        root.GetProperty("jobs").EnumerateArray().Select(j => new Job(State(j), RunnerName(Text(j, "runner_name")),
            [.. j.GetProperty("labels").EnumerateArray().Select(l => l.GetString() ?? "")], Time(j, "started_at"))));

    private static RunState State(JsonElement item) => Text(item, "status") switch
    {
        "completed" => Text(item, "conclusion") switch
        {
            "success" => RunState.Passed,
            "cancelled" => RunState.Cancelled,
            "skipped" or "neutral" or "stale" => RunState.Skipped,
            "action_required" => RunState.NeedsApproval,
            _ => RunState.Failed, // failure, timed_out, startup_failure
        },
        "in_progress" => RunState.Running,
        _ => RunState.Waiting, // queued, waiting, pending, requested
    };

    // GitHub's own machines are numbered, which says nothing.
    private static string RunnerName(string name) => name.StartsWith("GitHub Actions", StringComparison.OrdinalIgnoreCase) ? "GitHub" : name;

    private static string Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static DateTimeOffset Time(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetDateTimeOffset() : DateTimeOffset.MinValue;

    private static IReadOnlyList<T> Read<T>(string json, Func<JsonElement, IEnumerable<T>> read)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return [.. read(document.RootElement)];
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new GitHubException(GitHubProblem.Unreachable, "GitHub's answer couldn't be read.");
        }
    }
}
