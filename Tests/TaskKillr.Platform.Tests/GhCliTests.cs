using TaskKillr.Core.Runners;
using TaskKillr.Platform;

namespace TaskKillr.Platform.Tests;

/// <summary>Uses stand-ins for gh: these must pass without it, and must never touch a real sign-in.</summary>
public sealed class GhCliTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("TaskKillr.Tests.").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void FindsGhOnThePathThenInItsUsualFolder()
    {
        string usual = Directory.CreateDirectory(Path.Combine(_folder, "GitHub CLI")).FullName;
        string other = Directory.CreateDirectory(Path.Combine(_folder, "tools")).FullName;
        GhCli.Find($".;tools;{other}", _folder).Should().BeNull();
        File.WriteAllText(Path.Combine(usual, "gh.exe"), "");
        GhCli.Find(null, _folder).Should().Be(Path.Combine(usual, "gh.exe"));
        File.WriteAllText(Path.Combine(other, "gh.exe"), "");
        GhCli.Find($".;\"{other}\"", _folder).Should().Be(Path.Combine(other, "gh.exe"));
    }

    [Theory]
    [InlineData(4, "To get started with GitHub CLI, please run:  gh auth login", GitHubProblem.SignedOut)]
    [InlineData(1, "gh: Bad credentials (HTTP 401)", GitHubProblem.SignedOut)]
    [InlineData(1, "gh: Must have admin rights (HTTP 403)", GitHubProblem.Refused)]
    [InlineData(1, "gh: Not Found (HTTP 404)", GitHubProblem.Refused)]
    [InlineData(1, "gh: API rate limit exceeded (HTTP 403)", GitHubProblem.Unreachable)]
    [InlineData(1, "error connecting to api.github.com", GitHubProblem.Unreachable)]
    [InlineData(1, "", GitHubProblem.Unreachable)]
    public void ExplainsWhatWentWrong(int exit, string errors, GitHubProblem problem) => GhCli.Explain(exit, errors).Problem.Should().Be(problem);

    [Fact]
    public async Task MissingGhIsSaidSo()
    {
        Func<Task> read = () => new GhCli(() => null).GetAsync("user", TestContext.Current.CancellationToken);
        (await read.Should().ThrowAsync<GitHubException>()).Which.Problem.Should().Be(GitHubProblem.NotInstalled);
    }

    [Fact]
    public void ActsOnExactlyTheRunItWasGiven()
    {
        GhCli.ActArguments(RunAction.Cancel, "acme/game", 42).Should().Equal("run", "cancel", "42", "--repo", "github.com/acme/game");
        GhCli.ActArguments(RunAction.RerunFailed, "acme/game", 42).Should().Equal("run", "rerun", "42", "--failed", "--repo", "github.com/acme/game");
        GhCli.ActArguments(RunAction.RerunAll, "acme/game", 42).Should().Equal("run", "rerun", "42", "--repo", "github.com/acme/game");
    }

    [Theory]
    [InlineData("https://github.com/acme/game/actions/runs/1", true)]
    [InlineData("https://cli.github.com/", true)]
    [InlineData("http://github.com/", false)]
    [InlineData("https://github.com.example.invalid/", false)]
    [InlineData("https://github.com@example.invalid/", false)]
    [InlineData("https://cli.github.com:444/", false)]
    [InlineData("http://cli.github.com/", false)]
    [InlineData("file:///C:/Windows/notepad.exe", false)]
    [InlineData("calc.exe", false)]
    public void OpensOnlyGitHubPages(string url, bool opens) => ShellOpen.IsGitHub(url).Should().Be(opens);
}
