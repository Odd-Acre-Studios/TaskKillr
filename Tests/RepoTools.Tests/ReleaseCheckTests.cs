namespace RepoTools.Tests;

/// <summary>What is released and what isn't. GitHub is a stand-in: nothing goes online.</summary>
public sealed class ReleaseCheckTests : IDisposable
{
    private static readonly Answer NotFound = new(1, "", "gh: Not Found (HTTP 404)\n");

    private readonly TemporaryRepo _repo = new();
    private readonly StringWriter _output = new() { NewLine = "\n" };
    private Answer _repository = new(0, "public\n", "");
    private Answer _release = NotFound;

    private string AnswerFile => Path.Combine(_repo.Folder, "answer.txt");

    public void Dispose() => _repo.Dispose();

    [Fact]
    public void ANewVersionIsReleased() => Check("1.2.3").Should().Be("version=1.2.3\nrelease=true\n");

    [Fact]
    public void AReleasedVersionIsNotReleasedAgain()
    {
        _release = new Answer(0, "v1.2.3\n", "");

        Check("1.2.3").Should().Be("version=1.2.3\nrelease=false\n");
    }

    [Theory]
    [InlineData("gh: Server Error (HTTP 500)")]
    [InlineData("gh: API rate limit exceeded (HTTP 403)")]
    [InlineData("gh: Bad credentials (HTTP 401)")]
    [InlineData("error connecting to api.github.com")]
    [InlineData("")]
    public void AnyOtherErrorStopsInsteadOfReleasing(string error)
    {
        _release = new Answer(1, "", error);

        Stops("1.2.3");
    }

    [Theory]
    [InlineData("")]
    [InlineData("v1.2.4")]
    public void AnAnswerAboutSomethingElseStops(string tag)
    {
        _release = new Answer(0, tag, "");

        Stops("1.2.3");
    }

    [Fact]
    public void ARepositoryThatCannotBeReadStops()
    {
        _repository = NotFound;

        Stops("1.2.3");
    }

    [Theory]
    [InlineData("private")]
    [InlineData("")]
    public void ARepositoryThatIsNotPublicStops(string visibility)
    {
        _repository = new Answer(0, visibility, "");

        Stops("1.2.3");
    }

    [Theory]
    [InlineData("push", "refs/heads/other")]
    [InlineData("pull_request", "refs/pull/1/merge")]
    [InlineData("pull_request", "refs/heads/main")]
    public void OnlyMainReleases(string cause, string branch) => Check("1.2.3", cause, branch).Should().Be("version=1.2.3\nrelease=false\n");

    [Fact]
    public void ARunStartedByHandOnMainReleases() => Check("1.2.3", "workflow_dispatch").Should().Be("version=1.2.3\nrelease=true\n");

    [Fact]
    public void VersionZeroIsNeverReleased() => Check("0.0.0").Should().Be("version=0.0.0\nrelease=false\n");

    [Fact]
    public void AVersionThatIsNotThreeNumbersStops() => Stops("1.2");

    [Fact]
    public void AnOptionStops() => FluentActions.Invoking(() => ReleaseCheck.Run(_repo.Folder, ["--bogus"], _output)).Should().Throw<Problem>();

    [Fact]
    public void OnAPersonsComputerItAsksWhichRepoThisIs()
    {
        _repo.SetVersion("1.2.3");

        ReleaseCheck.Run(_repo.Folder, [], _output, new CiRun(InCi: false), GitHub).Should().Be(0);

        _output.ToString().Should().Be("Version 1.2.3 isn't released yet.\n");
    }

    private string Check(string version, string cause = "push", string branch = "refs/heads/main")
    {
        _repo.SetVersion(version);
        ReleaseCheck.Run(_repo.Folder, [], _output, new CiRun(true, cause, branch, "someone/app", AnswerFile), GitHub).Should().Be(0);
        _output.ToString().Should().NotBeEmpty("it says what it decided");
        return File.ReadAllText(AnswerFile);
    }

    private void Stops(string version)
    {
        FluentActions.Invoking(() => Check(version)).Should().Throw<Problem>();
        File.Exists(AnswerFile).Should().BeFalse("nothing was decided");
    }

    private Answer GitHub(string[] arguments) => string.Join(' ', arguments[..2]) switch
    {
        "repo view" => new Answer(0, "someone/app\n", ""),
        "api repos/someone/app" => _repository,
        "api repos/someone/app/releases/tags/v1.2.3" => _release,
        _ => throw new InvalidOperationException("asked something else: " + string.Join(' ', arguments)),
    };
}
