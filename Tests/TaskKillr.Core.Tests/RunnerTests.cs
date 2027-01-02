using Microsoft.Extensions.Time.Testing;
using TaskKillr.Core.Runners;

namespace TaskKillr.Core.Tests;

public sealed class RunnerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 12, 0, 0, TimeSpan.Zero);

    private static Run Finished(long id, double hoursAgo, RunState state = RunState.Passed) =>
        new("acme/game", id, 1, "CI", "", "main", "", state, Now.AddHours(-hoursAgo).AddMinutes(-5), Now.AddHours(-hoursAgo));

    private static Run Active(long id, RunState state, double hoursAgo = 0.1) =>
        new("acme/game", id, 1, "CI", "", "main", "", state, Now.AddHours(-hoursAgo), Now.AddHours(-hoursAgo));

    [Fact]
    public void OnlyTheLastTenFinishedRunsStay() =>
        RunList.Pick(Enumerable.Range(1, 15).Select(i => Finished(i, i * 0.1, i == 3 ? RunState.Failed : RunState.Passed)), Now)
            .Select(r => r.Id).Should().Equal(Enumerable.Range(1, 10).Select(i => (long)i));

    [Fact]
    public void FinishedRunsGoAfterSixHours() =>
        RunList.Pick([Finished(1, 5.9, RunState.Failed), Finished(2, 6.1, RunState.Failed)], Now).Select(r => r.Id).Should().Equal(1);

    [Fact]
    public void ActiveRunsAlwaysStayAndComeFirst()
    {
        Run[] runs = [.. Enumerable.Range(1, 12).Select(i => Finished(i, i * 0.1)), .. Enumerable.Range(20, 12).Select(i => Active(i, RunState.Running, 30)), Active(50, RunState.Waiting, 40)];
        IReadOnlyList<Run> picked = RunList.Pick(runs, Now);
        picked.Should().HaveCount(23);
        picked[0].Id.Should().Be(50, "waiting comes before running");
        picked.Skip(1).Take(12).Should().OnlyContain(r => r.State == RunState.Running);
    }

    [Fact]
    public void ARunWithNothingRunningAndAJobQueuedIsWaiting()
    {
        Job done = new Job(RunState.Passed, "one", [], Now.AddMinutes(-9));
        Job queued = new Job(RunState.Waiting, "", ["self-hosted", "X64", "unreal"], Now);
        Run run = Active(1, RunState.Running).With([done, queued]);
        run.State.Should().Be(RunState.Waiting);
        run.Runners.Should().BeEmpty();
        run.WaitingFor([new Runner("one", true, true, ["self-hosted", "x64", "Unreal"])]).Should().Be("Waiting for a free runner with: unreal");
        run.WaitingFor([new Runner("one", false, false, ["self-hosted", "X64", "unreal"])]).Should().Be("No online runner has all of: unreal");
        Active(1, RunState.Running).With([queued, new Job(RunState.Running, "two", [], Now)]).State.Should().Be(RunState.Running);
    }

    [Fact]
    public void AReRunsTimeLeavesOutJobsKeptFromBefore()
    {
        Run run = Active(1, RunState.Running, 0.5).With([new(RunState.Passed, "one", [], Now.AddHours(-3)), new(RunState.Running, "two", [], Now.AddMinutes(-4))]);
        run.Length(Now).Should().Be(TimeSpan.FromMinutes(4));
        run.Runners.Should().Equal("two");
        Active(2, RunState.Waiting, 0.5).Length(Now).Should().Be(TimeSpan.FromMinutes(30));
        Finished(3, 1).Length(Now).Should().Be(TimeSpan.FromMinutes(5));
    }

    [Theory]
    [InlineData("queued", "", RunState.Waiting)]
    [InlineData("pending", "", RunState.Waiting)]
    [InlineData("in_progress", "", RunState.Running)]
    [InlineData("completed", "success", RunState.Passed)]
    [InlineData("completed", "timed_out", RunState.Failed)]
    [InlineData("completed", "cancelled", RunState.Canceled)]
    [InlineData("completed", "action_required", RunState.NeedsApproval)]
    public void GitHubsStatesAreNamedPlainly(string status, string conclusion, RunState state) =>
        GitHubJson.Runs("acme/game", FakeGitHub.Runs((1, status, conclusion, Now))).Single().State.Should().Be(state);

    [Fact]
    public async Task ReadsRunnersRunsAndWhichRunnerEachIsOn()
    {
        FakeGitHub gitHub = new FakeGitHub();
        RunnerReading read = await new RunnerWatch(gitHub, new FakeTimeProvider(Now)).ReadAsync(TestContext.Current.CancellationToken);
        read.Runners.Select(r => (r.Name, r.Online, r.Busy)).Should().Equal(("alpha", true, true), ("beta", false, false));
        RunList.Telling(read.Runners[0].Tags).Should().Equal("Windows", "unreal");
        read.Runs.Select(r => (r.Id, r.Project, r.State, string.Join("+", r.Runners))).Should().Equal(
            (2, "game", RunState.Running, "alpha"), (1, "game", RunState.Failed, "alpha+GitHub"));
        gitHub.Asked.Should().NotContain(p => p.Contains("orgs/member/") || p.Contains("repos/empty/") || p.Contains("archived/actions"),
            "only organizations with runners that the user administers are read");
    }

    [Fact]
    public async Task QuietRepositoriesAndFinishedJobsAreNotReadEveryTime()
    {
        FakeGitHub gitHub = new FakeGitHub();
        FakeTimeProvider time = new FakeTimeProvider(Now);
        RunnerWatch watch = new RunnerWatch(gitHub, time);
        await Read();
        Count("quiet/actions/runs?").Should().Be(1);
        Count("runs/1/jobs").Should().Be(1);

        time.Advance(TimeSpan.FromMinutes(1));
        await Read();
        (Count("game/actions/runs?"), Count("quiet/actions/runs?"), Count("runs/2/jobs"), Count("runs/1/jobs"), Count("memberships")).Should().Be((1, 0, 1, 0, 0));

        time.Advance(TimeSpan.FromMinutes(10));
        await Read();
        (Count("quiet/actions/runs?"), Count("memberships")).Should().Be((1, 1));

        async Task Read()
        {
            gitHub.Asked.Clear();
            await watch.ReadAsync(TestContext.Current.CancellationToken);
        }

        int Count(string part) => gitHub.Asked.Count(p => p.Contains(part));
    }

    [Fact]
    public async Task EveryOrganizationRefusingMeansThePermissionIsMissing()
    {
        FakeGitHub gitHub = new FakeGitHub { Refuse = p => p.Contains("/actions/runners") };
        Func<Task> read = () => new RunnerWatch(gitHub, new FakeTimeProvider(Now)).ReadAsync(TestContext.Current.CancellationToken);
        (await read.Should().ThrowAsync<GitHubException>()).Which.Problem.Should().Be(GitHubProblem.NeedsPermission);

        gitHub.Refuse = p => p.StartsWith("user/memberships");
        (await read.Should().ThrowAsync<GitHubException>()).Which.Problem.Should().Be(GitHubProblem.NeedsPermission);

        gitHub.Refuse = p => p.Contains("orgs/empty/") || p.Contains("quiet/");
        await read.Should().NotThrowAsync("one organization or repository saying no doesn't hide the rest");
    }

    [Fact]
    public void NonsenseIsReportedNotCrashedOn()
    {
        foreach (string json in new[] { "", "{}", "[]", "<html>" })
            FluentActions.Invoking(() => GitHubJson.Runners(json)).Should().Throw<GitHubException>();
    }

    private sealed class FakeGitHub : IGitHub
    {
        public System.Collections.Concurrent.ConcurrentBag<string> Asked { get; } = [];
        public Func<string, bool> Refuse { get; set; } = _ => false;

        public static string Runs(params (long Id, string Status, string Conclusion, DateTimeOffset Time)[] runs) =>
            "{\"workflow_runs\":[" + string.Join(",", runs.Select(r =>
                $$"""{"id":{{r.Id}},"run_attempt":1,"name":"CI","display_title":"x","head_branch":"main","html_url":"","status":"{{r.Status}}","conclusion":{{(r.Conclusion.Length == 0 ? "null" : $"\"{r.Conclusion}\"")}},"run_started_at":"{{r.Time:O}}","updated_at":"{{r.Time:O}}"}""")) + "]}";

        public Task<string> GetAsync(string path, CancellationToken cancellationToken)
        {
            Asked.Add(path);
            if (Refuse(path))
                throw new GitHubException(GitHubProblem.Refused, "no");
            return Task.FromResult(path switch
            {
                _ when path.StartsWith("user/memberships") => """[{"role":"admin","organization":{"login":"acme"}},{"role":"admin","organization":{"login":"empty"}},{"role":"member","organization":{"login":"member"}}]""",
                _ when path.StartsWith("orgs/empty/actions/runners") => """{"runners":[]}""",
                _ when path.StartsWith("orgs/acme/actions/runners") => """
                    {"runners":[{"name":"beta","status":"offline","busy":false,"labels":[]},
                    {"name":"alpha","status":"online","busy":true,"labels":[{"name":"self-hosted"},{"name":"Windows"},{"name":"X64"},{"name":"unreal"}]}]}
                    """,
                _ when path.StartsWith("orgs/acme/repos") => $$"""
                    [{"full_name":"acme/game","pushed_at":"{{Now.AddDays(-1):O}}","archived":false},{"full_name":"acme/quiet","pushed_at":"{{Now.AddDays(-90):O}}","archived":false},
                    {"full_name":"acme/archived","pushed_at":null,"archived":true}]
                    """,
                _ when path.StartsWith("repos/acme/game/actions/runs?") => Runs((1, "completed", "failure", Now.AddHours(-1)), (2, "in_progress", "", Now.AddMinutes(-5)), (3, "completed", "success", Now.AddHours(-9))),
                _ when path.StartsWith("repos/acme/quiet/actions/runs?") => Runs(),
                _ when path.Contains("runs/1/jobs") => """{"jobs":[{"status":"completed","conclusion":"success","runner_name":"alpha","labels":[]},{"status":"completed","conclusion":"failure","runner_name":"GitHub Actions 12","labels":[]}]}""",
                _ when path.Contains("runs/2/jobs") => """{"jobs":[{"status":"in_progress","conclusion":null,"runner_name":"alpha","labels":["unreal"]},{"status":"queued","conclusion":null,"runner_name":null,"labels":["unreal"]}]}""",
                _ => throw new InvalidOperationException("Not expected: " + path),
            });
        }

        public Task ActAsync(RunAction action, string repository, long run, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SignInAsync(bool addPermission, Action<string> showCode, CancellationToken cancellationToken) => Task.CompletedTask;

        public void Open(string url)
        {
        }
    }
}
