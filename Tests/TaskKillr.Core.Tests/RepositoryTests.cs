using System.Text.Json;
using System.Text.RegularExpressions;

namespace TaskKillr.Core.Tests;

/// <summary>Rules for the repository that nothing else would notice being broken.</summary>
public sealed partial class RepositoryTests
{
    private const string WordList = "conventions/us-english-words.txt";

    /// <summary>What GitHub itself calls a run that was stopped. Code that reads its answers needs it, in quotes.</summary>
    private const string GitHubsWord = "\"cancel" + "led\"";

    [Fact]
    public void EverythingIsPlainAscii()
    {
        Lines().Where(line => line.Text.Any(character => character > 0x7F)).Select(line => line.Place)
            .Should().BeEmpty("write \"-\", \"...\" and straight quotes, and any other character as an escape");
    }

    [Fact]
    public void EverythingIsInAmericanEnglish()
    {
        Dictionary<string, string> words = Repository.Read(WordList).Split('\n')
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.OrdinalIgnoreCase);
        // A list that lost its words would find nothing and still pass. Raise this when words are added; never lower it.
        words.Count.Should().BeGreaterThanOrEqualTo(242);

        Lines().Where(line => !line.Place.StartsWith(WordList))
            .SelectMany(line => Word().Matches(line.Text.Replace(GitHubsWord, "")).Where(word => words.ContainsKey(word.Value)).Select(word => $"{line.Place} {word.Value}: {words[word.Value]}"))
            .Should().BeEmpty();
    }

    [Fact]
    public void CoreNeedsNothingButDotNet()
    {
        Repository.Read("Src/TaskKillr.Core/TaskKillr.Core.csproj").Should()
            .NotContain("PackageReference").And.NotContain("ProjectReference").And.Contain("<TargetFramework>net10.0</TargetFramework>");
        Repository.OwnFiles().Where(file => file.StartsWith("Src/TaskKillr.Core/") && NativeCall().IsMatch(Repository.Read(file)))
            .Should().BeEmpty("calls into Windows belong in Platform");
    }

    [Theory]
    [InlineData("useDefault = true")]
    [InlineData("id = \"non-placeholder-url\"")]
    [InlineData("id = \"user-folder-path\"")]
    [InlineData("id = \"mac-home-folder\"")]
    [InlineData("id = \"lan-address\"")]
    [InlineData("id = \"email-address\"")]
    public void TheSecretScanKeepsEveryRule(string rule) => Repository.Read(".gitleaks.toml").Should().Contain(rule);

    [Fact]
    public void SecretsAreLookedForBeforeEachCommitAndInTheWholeHistory()
    {
        Repository.Read(".githooks/pre-commit").Should().Contain("gitleaks git --staged --config .gitleaks.toml");
        Repository.Read("Scripts/check-repo.sh").Should().Contain("gitleaks git . --config .gitleaks.toml");
        Repository.Read(".github/workflows/ci.yml").Should().Contain("fetch-depth: 0").And.Contain("run: ./Scripts/check-repo.sh");
    }

    [Fact]
    public void ABuildIsNeverStoppedForANewerOne() =>
        Repository.Read(".github/workflows/ci.yml").Should().Contain("cancel-in-progress: false").And.NotContain("cancel-in-progress: true");

    [Fact]
    public void AddressesNameTheStudio()
    {
        Repository.Read("LICENSE").Should().StartWith("MIT License").And.Contain("Odd Acre Studios");
        // An app that keeps its address out of its source takes it from the computer that builds the release.
        Repository.Read("Directory.Build.props").Should().ContainAny("<AppRepositoryUrl>https://github.com/Odd-Acre-Studios/", ">$(GITHUB_SERVER_URL)/$(GITHUB_REPOSITORY)</AppRepositoryUrl>");
    }

    [Fact]
    public void EveryDownloadHasAnAddressALicenseAndAChecksum()
    {
        using JsonDocument list = JsonDocument.Parse(Repository.Read("tools/tools.json"));
        foreach (JsonElement item in list.RootElement.EnumerateArray())
        {
            item.GetProperty("address").GetString().Should().StartWith("https://").And.Contain(item.GetProperty("version").GetString());
            item.GetProperty("license").GetString().Should().NotBeNullOrEmpty();
            item.GetProperty("sha256").GetString().Should().MatchRegex("^[0-9a-f]{64}$");
        }
        list.RootElement.EnumerateArray().GroupBy(item => item.GetProperty("tool").GetString())
            .Should().OnlyContain(tool => tool.Count() == 4, "each is there for Windows, both kinds of Mac, and Linux");
    }

    /// <summary>Windows doesn't care, but on a Mac and in CI a script without this mark doesn't start.</summary>
    [Fact]
    public void EveryScriptIsMarkedAsRunnableInGit() =>
        Repository.NotRunnable().Should().BeEmpty("run: git update-index --chmod=+x <file>");

    private static IEnumerable<(string Place, string Text)> Lines() =>
        Repository.OwnFiles().SelectMany(file => Repository.Read(file).Split('\n').Select((text, index) => ($"{file}:{index + 1}", text)));

    [GeneratedRegex("[A-Za-z]+")]
    private static partial Regex Word();

    [GeneratedRegex(@"\[(DllImport|LibraryImport)\b")]
    private static partial Regex NativeCall();
}
