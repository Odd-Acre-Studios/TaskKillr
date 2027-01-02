using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace RepoTools.Tests;

/// <summary>Getting the small programs. Nothing is downloaded: a made-up archive stands in.</summary>
public sealed class SetupTests : IDisposable
{
    private readonly TemporaryRepo _repo = new();
    private readonly StringWriter _output = new() { NewLine = "\n" };

    private static string FileName => OperatingSystem.IsWindows() ? "tool.exe" : "tool";

    private string Tools => Path.Combine(_repo.Folder, ".tools");

    private string Program => Path.Combine(Tools, FileName);

    public void Dispose() => _repo.Dispose();

    [Theory]
    [InlineData("tool.zip")]
    [InlineData("tool.tar.gz")]
    public void AMissingToolIsAdded(string file)
    {
        byte[] archive = Archive(file, "tool 1.2.3");

        Get(Described(file, archive), archive).Should().BeTrue();

        File.ReadAllText(Program).Should().Be("tool 1.2.3");
        _output.ToString().Should().Be("tool 1.2.3 was added\n");
    }

    [Fact]
    public void AnotherFileThanTheListDescribesIsNeverUsed()
    {
        Download download = Described("tool.zip", Archive("tool.zip", "tool 1.2.3"));

        FluentActions.Invoking(() => Get(download, Archive("tool.zip", "tool 1.2.3, and something bad"))).Should().Throw<Problem>();

        Directory.Exists(Tools).Should().BeFalse();
    }

    [Fact]
    public void AnOlderVersionIsReplaced()
    {
        Directory.CreateDirectory(Tools);
        File.WriteAllText(Program, "tool 1.2.2");
        byte[] archive = Archive("tool.zip", "tool 1.2.3");

        Get(Described("tool.zip", archive), archive).Should().BeTrue();

        File.ReadAllText(Program).Should().Be("tool 1.2.3");
    }

    [Fact]
    public void AToolThatIsThereIsNotDownloadedAgain()
    {
        Directory.CreateDirectory(Tools);
        File.WriteAllText(Program, "tool 1.2.3");

        Get(Described("tool.zip", []), null).Should().BeTrue();

        _output.ToString().Should().Be("tool 1.2.3 is there\n");
    }

    [Fact]
    public void CheckingOnlySaysWhatIsMissing()
    {
        Get(Described("tool.zip", []), null, check: true).Should().BeFalse();

        _output.ToString().Should().Be("tool 1.2.3 is missing\n");
        Directory.Exists(Tools).Should().BeFalse();
    }

    [Fact]
    public void ADownloadThatRunsAsAnotherVersionIsAProblem()
    {
        byte[] archive = Archive("tool.zip", "tool 9.9.9");

        FluentActions.Invoking(() => Get(Described("tool.zip", archive), archive)).Should().Throw<Problem>();
    }

    [Fact]
    public void AnArchiveWithoutTheToolIsAProblem()
    {
        byte[] archive = Archive("tool.zip", "text", "readme.txt");

        FluentActions.Invoking(() => Get(Described("tool.zip", archive), archive)).Should().Throw<Problem>();
    }

    [Fact]
    public void TheListHasEachToolOnceForThisComputer() =>
        Setup.ForThisComputer(File.ReadAllText(Path.Combine(Repo.FindRoot(), "tools", "tools.json"))).Select(download => download.Tool)
            .Should().BeEquivalentTo("gitleaks", "shellcheck", "actionlint");

    [Fact]
    public void AnOptionThatDoesNotExistStops() => FluentActions.Invoking(() => Setup.Run(_repo.Folder, ["--bogus"], _output)).Should().Throw<Problem>();

    private bool Get(Download download, byte[]? archive, bool check = false) => Setup.GetTool(download, Tools, check, _output,
        address => address == download.Address && archive is not null ? archive : throw new InvalidOperationException("nothing should be downloaded"),
        File.ReadAllText);

    private static Download Described(string file, byte[] archive) =>
        new("tool", "1.2.3", "MIT", "here", "https://example.com/" + file, Convert.ToHexStringLower(SHA256.HashData(archive)));

    private static byte[] Archive(string file, string content, string? name = null)
    {
        string path = "tool-1.2.3/" + (name ?? FileName);
        using MemoryStream bytes = new();
        if (file.EndsWith(".zip"))
        {
            using ZipArchive zip = new(bytes, ZipArchiveMode.Create, leaveOpen: true);
            using Stream entry = zip.CreateEntry(path).Open();
            entry.Write(Encoding.UTF8.GetBytes(content));
        }
        else
        {
            using GZipStream packed = new(bytes, CompressionMode.Compress, leaveOpen: true);
            using TarWriter tar = new(packed);
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, path) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content)) });
        }
        return bytes.ToArray();
    }
}
