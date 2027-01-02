namespace RepoTools.Tests;

public sealed class ProgramTests
{
    [Fact]
    public void AProblemEndsWithAnError() =>
        Program.Run(["go"], new Dictionary<string, Func<string[], int>> { ["go"] = _ => throw new Problem("no") }).Should().Be(1);

    [Theory]
    [InlineData]
    [InlineData("something-else")]
    public void AnUnknownCommandEndsWithAnError(params string[] words) => Program.Main(words).Should().Be(1);

    [Fact]
    public void AProgramThatIsNotThereIsAProblem() =>
        FluentActions.Invoking(() => Programs.Ask("no-such-program-here", ".")).Should().Throw<Problem>().WithMessage("*was not found*");

    [Theory]
    [InlineData("setup")]
    [InlineData("release-check")]
    [InlineData("bump-version")]
    public void EachScriptStartsItsOwnCommand(string command) =>
        File.ReadAllText(Path.Combine(Repo.FindRoot(), "Scripts", command + ".sh")).ReplaceLineEndings("\n")
            .Should().EndWith($"\ndotnet run --project tools/RepoTools -- {command} \"$@\"\n");
}
