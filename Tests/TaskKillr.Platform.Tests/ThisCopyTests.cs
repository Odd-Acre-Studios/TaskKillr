using System.Diagnostics;
using TaskKillr.Core;
using Velopack.Locators;

namespace TaskKillr.Platform.Tests;

/// <summary>Each kind of copy, as a folder laid out the way Velopack lays it out.</summary>
public sealed class ThisCopyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TaskKillr.Tests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("TaskKillr.exe")]
    [InlineData(@"cli\taskkillr.exe")]
    public void APortableCopyKeepsItsDataBesideTheProgram(string program)
    {
        LayOut(portable: true);
        ThisCopy copy = Find(program);

        copy.Kind.Should().Be(Copy.Portable);
        copy.Paths.Root.Should().Be(Path.Combine(_root, "Data"), "an update replaces only the folder 'current'");
    }

    [Theory]
    [InlineData("TaskKillr.exe")]
    [InlineData(@"cli\taskkillr.exe")]
    public void AnInstalledCopyUsesTheUsersFolder(string program)
    {
        LayOut(portable: false);
        ThisCopy copy = Find(program);

        copy.Kind.Should().Be(Copy.Installed);
        copy.Paths.Root.Should().Be(AppPaths.ForCurrentUser(dev: false).Root);
    }

    [Fact]
    public void ABuildFolderIsADevCopy() => Find("TaskKillr.exe").Kind.Should().Be(Copy.Dev);

    [Fact]
    public void CopiesWithTheirOwnDataRunSideBySide()
    {
        string dev = Find("TaskKillr.exe").InstanceName;
        LayOut(portable: false);
        string installed = Find("TaskKillr.exe").InstanceName;
        LayOut(portable: true);
        string portable = Find("TaskKillr.exe").InstanceName;

        new[] { dev, installed, portable }.Should().OnlyHaveUniqueItems();
        Find("TaskKillr.exe").InstanceName.Should().Be(portable);
    }

    private ThisCopy Find(string program) => ThisCopy.Find(new WindowsVelopackLocator(new StartedFrom(Path.Combine(_root, "current", program)), null));

    private void LayOut(bool portable)
    {
        Directory.CreateDirectory(Path.Combine(_root, "current"));
        File.WriteAllText(Path.Combine(_root, "Update.exe"), "");
        File.WriteAllText(Path.Combine(_root, "current", "sq.version"), """
            <?xml version="1.0" encoding="utf-8"?>
            <package xmlns="http://schemas.microsoft.com/packaging/2010/07/nuspec.xsd">
              <metadata><id>TaskKillr</id><version>1.2.3</version><channel>win</channel><mainExe>TaskKillr.exe</mainExe></metadata>
            </package>
            """);
        if (portable)
            File.WriteAllText(Path.Combine(_root, ".portable"), "");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private sealed class StartedFrom(string path) : IProcessImpl
    {
        public string GetCurrentProcessPath() => path;

        public uint GetCurrentProcessId() => (uint)Environment.ProcessId;

        public void StartProcess(string exePath, IEnumerable<string> args, string? workDir, bool showWindow) => throw new UnreachableException();

        public void Exit(int exitCode) => throw new UnreachableException();
    }
}
