namespace RepoTools.Tests;

public sealed class BumpVersionTests : IDisposable
{
    private readonly TemporaryRepo _repo = new();
    private readonly StringWriter _output = new() { NewLine = "\n" };

    public void Dispose() => _repo.Dispose();

    [Theory]
    [InlineData("1.9.5", "", "1.9.6")]
    [InlineData("1.9.5", "Patch", "1.9.6")]
    [InlineData("1.9.5", "Minor", "1.10.0")]
    [InlineData("1.9.5", "Major", "2.0.0")]
    public void TheVersionIsRaised(string from, string part, string to)
    {
        _repo.SetVersion(from);

        BumpVersion.Run(_repo.Folder, part.Length == 0 ? [] : [part], _output).Should().Be(0);

        _output.ToString().Should().Be($"{from} -> {to}\n");
        _repo.Props.Should().Be(TemporaryRepo.PropsWith(to), "nothing else in the file changes");
    }

    [Theory]
    [InlineData("1.9.5", "Mayor")]
    [InlineData("1.9.5", "--help")]
    [InlineData("1.9.5", "Major", "Minor")]
    [InlineData("1.9", "Patch")]
    [InlineData("1.9.5.1", "Patch")]
    [InlineData("1.09.5", "Patch")]
    [InlineData("1.9.5-beta", "Patch")]
    [InlineData("", "Patch")]
    public void AnythingElseLeavesTheVersionAlone(string version, params string[] options)
    {
        _repo.SetVersion(version);

        FluentActions.Invoking(() => BumpVersion.Run(_repo.Folder, options, _output)).Should().Throw<Problem>();

        _repo.Props.Should().Be(TemporaryRepo.PropsWith(version));
    }
}
