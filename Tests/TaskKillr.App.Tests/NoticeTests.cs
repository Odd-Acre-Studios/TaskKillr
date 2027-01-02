using TaskKillr.Tests;

namespace TaskKillr.App.Tests;

/// <summary>What the app ships is named in THIRD-PARTY-NOTICES.md, and every license that file points to ships too.</summary>
public sealed class NoticeTests
{
    [Fact]
    public void EveryPackageInTheAppIsListed()
    {
        ShippedPackages.Of("TaskKillr").Should().Contain(["Avalonia", "Velopack", "SkiaSharp.NativeAssets.Win32"]);

        ShippedPackages.Unlisted("TaskKillr").Should().BeEmpty("add it to THIRD-PARTY-NOTICES.md, with its license");
    }

    [Fact]
    public void EveryLicenseTheNoticesPointToShips()
    {
        // In a table row the names after the colon in the last column are files or folders. .NET's own is checked by pack.sh.
        List<string> pointedTo = [.. ShippedPackages.Notices.Split('\n')
            .Where(line => line.StartsWith('|') && line.Contains(": `"))
            .SelectMany(line => line[(line.LastIndexOf(": `") + 2)..].Split('`').Where((_, index) => index % 2 == 1))
            .Where(name => name != "Microsoft.NETCore.App.Runtime.win-x64")];
        pointedTo.Should().HaveCountGreaterThan(5);

        string program = AppContext.BaseDirectory;
        pointedTo.Where(name => !Path.Exists(Path.Combine(program, "licenses", name)) && !Path.Exists(Path.Combine(program, name))).Should().BeEmpty();
        File.Exists(Path.Combine(program, "LICENSE.txt")).Should().BeTrue();
    }
}
