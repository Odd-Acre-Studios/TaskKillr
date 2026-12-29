using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using TaskKillr.Core.Processes;
using TaskKillr.Core.Settings;
using TaskKillr.Platform;

namespace TaskKillr.Platform.Tests;

/// <summary>Against real Windows, touching only processes these tests start.</summary>
public sealed class PlatformTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("TaskKillr.Tests.").FullName;
    private readonly ProcessReader _reader = new();

    public void Dispose()
    {
        _reader.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void ReadsAProcessAsWindowsKnowsIt()
    {
        using Process self = Process.GetCurrentProcess();
        ProcessRecord read = _reader.Read().Single(p => p.Id == self.Id);
        read.Key.StartedUtc.Should().Be(self.StartTime.ToUniversalTime());
        read.Name.Should().Be(Path.GetFileName(Environment.ProcessPath));
        read.Path.Should().BeEquivalentTo(Environment.ProcessPath);
        read.CommandLine.Should().Contain(Path.GetFileNameWithoutExtension(Environment.ProcessPath!));
        read.CpuTime.Should().BeCloseTo(self.TotalProcessorTime, TimeSpan.FromSeconds(5));
        read.Memory.Should().BeInRange(1024 * 1024, self.WorkingSet64 * 2);
        read.Threads.Should().BeInRange(1, 1000);
        read.Handles.Should().BeInRange(1, 100_000);
    }

    [Fact]
    public void ReadsTheMachineQuickly()
    {
        _reader.Read();
        var clock = Stopwatch.StartNew();
        _reader.Read().Count.Should().BeGreaterThan(20);
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void SeesThePortsAProcessListensOn()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        _reader.Read().Single(p => p.Id == Environment.ProcessId).Ports.Should()
            .Contain(((IPEndPoint)tcp.LocalEndpoint).Port.ToString()).And.Contain(((IPEndPoint)udp.Client.LocalEndPoint!).Port + "/udp");
    }

    [Fact]
    public void SeesTheFilesAProcessHasOpen()
    {
        string path = Path.Combine(_folder, "held.txt");
        using FileStream open = File.Create(path);
        ProcessKey self = _reader.Read().Single(p => p.Id == Environment.ProcessId).Key;
        HeldFiles held = new HeldFilesReader().Read(self, TestContext.Current.CancellationToken);
        held.Files.Should().Contain(f => f.EndsWith(@"\held.txt", StringComparison.OrdinalIgnoreCase)).And.Contain(f => f.EndsWith("TaskKillr.Platform.dll", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task KillsAProcessAndWhatItStarted()
    {
        using Process parent = StartTree();
        ProcessRecord[] family = await FamilyAsync(parent.Id);

        KillReport report = new KillService(_reader, new ProcessKiller(), Environment.ProcessId).Kill(family[0], withChildren: true);

        report.Succeeded.Should().BeTrue(report.Text);
        report.Elevated.Should().BeFalse("these are our own: no prompt");
        _reader.Read().Select(p => p.Key).Should().NotContain(family.Select(p => p.Key));
    }

    [Fact]
    public async Task AWrongStartTimeKillsNothing()
    {
        using Process parent = StartTree();
        try
        {
            ProcessKey real = (await FamilyAsync(parent.Id))[0].Key;
            var stale = real with { Started = real.Started - 1 };
            new ProcessKiller().Kill([stale])[stale].Should().Be(KillResult.Gone);
            parent.HasExited.Should().BeFalse();
        }
        finally
        {
            parent.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public void AGameIsKnownByItsProjectFolderOrItsBuild()
    {
        string unreal = Path.Combine(_folder, "Starfall", "Binaries", "Win64");
        string unity = Path.Combine(_folder, "Exported");
        Directory.CreateDirectory(unreal);
        Directory.CreateDirectory(unity);
        File.WriteAllText(Path.Combine(_folder, "Starfall", "Starfall.uproject"), "{}");
        File.WriteAllText(Path.Combine(unity, "UnityPlayer.dll"), "");

        var finder = new GameFinder();
        finder.EngineOf(Path.Combine(unreal, "Starfall.exe"), []).Should().Be(Engine.Unreal);
        finder.EngineOf(Path.Combine(unity, "Game.exe"), []).Should().BeNull();
        finder.EngineOf(Path.Combine(unity, "Game.exe"), [unity]).Should().Be(Engine.Unity);
    }

    [Fact]
    public async Task AProcessStillSaysWhichRepositoryItWasLaunchedFrom()
    {
        string inside = Path.Combine(_folder, "burrow", "Tools");
        Directory.CreateDirectory(inside);
        Directory.CreateDirectory(Path.Combine(_folder, "burrow", ".git"));
        var start = new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory };
        start.Environment["PWD"] = inside.Replace('\\', '/');
        using Process process = Process.Start(start)!;
        try
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
            var finder = new ProjectFinder();
            IReadOnlyList<string> folders = finder.StartFolders(_reader.Read().Single(p => p.Id == process.Id).Key);
            folders.Should().HaveCount(2, "its working directory and PWD, and nothing else of its environment");
            folders.Select(finder.ProjectAt).Should().Equal(null, "burrow");
        }
        finally
        {
            process.Kill();
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public void AnEngineBuiltFromSourceIsNotAProject()
    {
        string engine = Path.Combine(_folder, "UE_Source");
        Directory.CreateDirectory(Path.Combine(engine, "Engine", "Binaries", "Win64"));
        Directory.CreateDirectory(Path.Combine(engine, ".git"));
        new ProjectFinder().ProjectAt(Path.Combine(engine, "Engine", "Binaries", "Win64")).Should().BeNull();
    }

    [Fact]
    public void ADotNetAppIsKnownOnlyInsideARepository()
    {
        foreach (string place in new[] { "installed", "repo" })
        {
            Directory.CreateDirectory(Path.Combine(_folder, place, "bin"));
            File.WriteAllText(Path.Combine(_folder, place, "bin", "MyApp.runtimeconfig.json"), "{}");
        }
        Directory.CreateDirectory(Path.Combine(_folder, "repo", ".git"));
        var finder = new GameFinder();
        finder.EngineOf(Path.Combine(_folder, "repo", "bin", "MyApp.exe"), []).Should().Be(Engine.DotNet);
        finder.EngineOf(Path.Combine(_folder, "repo", "bin", "other.exe"), []).Should().BeNull();
        finder.EngineOf(Path.Combine(_folder, "installed", "bin", "MyApp.exe"), []).Should().BeNull();
    }

    [Fact]
    public void ARunnersJobIsTheFirstOneRecordedAfterItsWorkerStarted()
    {
        DateTime started = new(2026, 1, 2, 12, 0, 0, DateTimeKind.Utc);
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, ".runner"), """{"workFolder":"jobs"}""");
        var worker = new ProcessRecord(new ProcessKey(5, started.ToFileTimeUtc()), 1, "Runner.Worker.exe") { Path = Path.Combine(_folder, "bin", "Runner.Worker.exe") };
        var finder = new ProjectFinder();

        Record("earlier", -60);
        finder.JobProject(worker).Should().BeNull("its own job isn't recorded yet, and the last one's is not it");
        Record("later", 90);
        Record("burrow", 2);
        finder.JobProject(worker).Should().Be("burrow");
        finder.JobProject(worker with { Path = null }).Should().Be("burrow", "it's remembered");

        void Record(string repository, int seconds)
        {
            string file = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "jobs", "_PipelineMapping", "someone", repository)).FullName, "PipelineFolder.json");
            File.WriteAllText(file, "{}");
            File.SetLastWriteTimeUtc(file, started.AddSeconds(seconds));
        }
    }

    [Fact]
    public void AnotherAccountsProgramStillHasAPath() =>
        _reader.Read().First(p => p.Name.Equals("services.exe", StringComparison.OrdinalIgnoreCase)).Path
            .Should().BeEquivalentTo(Path.Combine(Environment.SystemDirectory, "services.exe"));

    [Fact]
    public void SettingsSurviveARestart()
    {
        string path = Path.Combine(_folder, "new", "settings.json");
        AppSettings settings = AppSettings.Default with { Window = new WindowPlacement(-1900, 40, 1100, 700, true) };
        new SettingsStore(path).Load().Should().Be(AppSettings.Default);
        new SettingsStore(path).Save(settings).Should().BeTrue();
        new SettingsStore(path).Load().Should().BeEquivalentTo(settings);
    }

    // cmd, which starts ping, which waits.
    private static Process StartTree() => Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 60 127.0.0.1 > nul") { UseShellExecute = false, CreateNoWindow = true })!;

    private async Task<ProcessRecord[]> FamilyAsync(int parent)
    {
        for (int i = 0; i < 100; i++)
        {
            IReadOnlyList<ProcessRecord> all = _reader.Read();
            if (all.FirstOrDefault(p => p.ParentId == parent && p.Name.Equals("ping.exe", StringComparison.OrdinalIgnoreCase)) is { } child)
                return [all.Single(p => p.Id == parent), child];
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
        throw new InvalidOperationException("ping never started");
    }
}
