using TaskKillr.Core;

namespace TaskKillr.Platform.Tests;

public sealed class EarlierDataTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("TaskKillr.Tests.").FullName;

    private AppPaths Now => new(Path.Combine(_folder, "Data"));
    private AppPaths Earlier => new(Path.Combine(_folder, "App"));

    public EarlierDataTests()
    {
        Directory.CreateDirectory(Earlier.Root);
        File.WriteAllText(Earlier.Settings, "earlier");
    }

    [Fact]
    public void APortableCopyTakesTheSharedSettingsAlongOnce()
    {
        EarlierData.BringAlong(Copy.Portable, Now, Earlier);
        File.ReadAllText(Now.Settings).Should().Be("earlier");
        File.ReadAllText(Earlier.Settings).Should().Be("earlier", "an installed copy may still use them");

        File.WriteAllText(Now.Settings, "its own");
        EarlierData.BringAlong(Copy.Portable, Now, Earlier);
        File.ReadAllText(Now.Settings).Should().Be("its own");
    }

    [Theory]
    [InlineData(Copy.Installed)]
    [InlineData(Copy.Dev)]
    public void OtherCopiesTakeNothing(Copy copy)
    {
        EarlierData.BringAlong(copy, Now, Earlier);
        File.Exists(Now.Settings).Should().BeFalse();
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
