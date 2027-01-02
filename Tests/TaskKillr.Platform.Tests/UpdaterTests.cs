namespace TaskKillr.Platform.Tests;

public sealed class UpdaterTests
{
    [Fact]
    public void ACopyRunFromABuildFolderIsNotInstalled() =>
        new VelopackUpdater("https://github.com/someone/app").IsInstalled.Should().BeFalse();

    [Fact]
    public void ACopyBuiltWithoutAnAddressRunsWithoutUpdates() => new VelopackUpdater("").IsInstalled.Should().BeFalse();
}
