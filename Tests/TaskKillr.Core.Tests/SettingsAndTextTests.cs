using TaskKillr.Core.Diagnostics;
using TaskKillr.Core.Processes;
using TaskKillr.Core.Settings;

namespace TaskKillr.Core.Tests;

public sealed class SettingsAndTextTests
{
    [Fact]
    public void SettingsRoundTripWithTheWindowMaximizedOnAnotherMonitor()
    {
        AppSettings settings = new()
        {
            Window = new WindowPlacement(-1700, 100, 1200, 800, Maximized: true), OpenPage = "Unity", RefreshSeconds = 30, SortBy = SortColumn.Memory,
            SortDescending = false, ShowGames = false, ProjectFolders = [@"D:\Builds"], ExtraPrograms = ["node", "python"],
            ShowRunners = false, RunnersOpen = false, RunnersHeight = 320, RunnersWidth = 250,
        };
        AppSettings.FromJson(settings.ToJson()).Should().BeEquivalentTo(settings);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"sortBy":"Nonsense"}""")]
    [InlineData("""{"page":70,"refreshSeconds":0,"runnersHeight":-5,"runnersWidth":9,"projectFolders":null,"window":{"x":1,"y":2,"width":0,"height":700}}""")]
    public void UnusableSettingsBecomeTheDefaults(string json) =>
        AppSettings.FromJson(json).Should().BeEquivalentTo(AppSettings.Default);

    [Theory]
    [InlineData(5, "5s")]
    [InlineData(3_725, "1h 2m")]
    [InlineData(125, "2m 5s")]
    [InlineData(273_600, "3d 4h")]
    public void UptimeReadsShort(int seconds, string text) => Format.Uptime(TimeSpan.FromSeconds(seconds)).Should().Be(text);

    [Theory]
    [InlineData(0, "-")]
    [InlineData(83_000_000, "79 MB")]
    [InlineData(6_657_199_309, "6.2 GB")]
    public void MemoryReadsShort(long bytes, string text) => Format.Bytes(bytes).Should().Be(text);

    [Fact]
    public void TheTextForAnAgentSaysWhatItIsAndHidesSecrets()
    {
        ProcessRecord process = Make.Process(42, "UnrealEditor-Cmd.exe", parent: 7, line: "UnrealEditor-Cmd.exe Starfall.uproject -run=Cook -token=abc123");
        TrackedProcess tracked = new ProcessTracker(new NoGames(), new FakeProjects(), 1, 0).Track([process], TrackerOptions.Default, 0).Single();
        string text = Format.ForAgent(tracked, process.Key.StartedUtc.AddMinutes(90), new LogRedactor().HideSecrets);
        text.Should().Contain("PID 42").And.Contain("Orphaned").And.Contain("Up: 1h 30m").And.Contain("Project: Starfall").And.Contain("-run=Cook")
            .And.NotContain("abc123");
    }
}

/// <summary>The repository is public: what keeps secrets and personal details out must not quietly go missing.</summary>
public sealed class PublicRepositoryTests
{
    [Theory]
    [InlineData("useDefault = true")]
    [InlineData("id = \"non-placeholder-url\"")]
    [InlineData("id = \"user-folder-path\"")]
    [InlineData("id = \"lan-address\"")]
    [InlineData("id = \"email-address\"")]
    public void TheScanKeepsEveryRule(string rule) => File.ReadAllText(RepositoryPaths.Resolve(".gitleaks.toml")).Should().Contain(rule);

    [Fact]
    public void CommitsAndTheWholeHistoryAreScanned()
    {
        File.ReadAllText(RepositoryPaths.Resolve(".githooks/pre-commit")).Should().Contain("gitleaks git --staged");
        File.ReadAllText(RepositoryPaths.Resolve(".github/workflows/ci.yml")).Should().Contain("fetch-depth: 0").And.Contain("gitleaks git . --config .gitleaks.toml");
    }

    [Fact]
    public void ThePackagingToolMatchesTheLibrary()
    {
        string version = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(RepositoryPaths.Resolve("Directory.Packages.props")), "\"Velopack\" Version=\"([^\"]+)\"").Groups[1].Value;
        File.ReadAllText(RepositoryPaths.Resolve(".github/workflows/release.yml")).Should().Contain("vpk --version " + version);
    }
}
