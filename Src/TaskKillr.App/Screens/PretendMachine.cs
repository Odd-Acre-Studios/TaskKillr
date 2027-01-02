using TaskKillr.Core.Processes;

namespace TaskKillr.App.Screens;

/// <summary>A PC whose processes are only a list: killing one takes it off.</summary>
internal sealed class PretendMachine(DateTimeOffset now) : IProcessSource, IProcessKiller, IHeldFilesReader, IProjectFinder
{
    public static readonly DateTimeOffset Now = StoppedClock.Moment;

    private readonly List<ProcessRecord> _running = [];

    public PretendMachine() : this(Now)
    {
    }

    /// <summary>Nothing here can be killed.</summary>
    public bool IsStubborn { get; set; }

    /// <summary>The next readings fail.</summary>
    public bool IsUnreadable { get; set; }

    public ProcessRecord Add(int id, string name, int parent = 0, string? line = null, int upMinutes = 10, Func<ProcessRecord, ProcessRecord>? with = null)
    {
        ProcessRecord process = new ProcessRecord(new ProcessKey(id, now.AddMinutes(-upMinutes).ToFileTime()), parent, name) { CommandLine = line ?? name };
        process = with?.Invoke(process) ?? process;
        lock (_running)
            _running.Add(process);
        return process;
    }

    public void End(int id)
    {
        lock (_running)
            _running.RemoveAll(p => p.Id == id);
    }

    public IReadOnlyList<int> Ids => [.. Read().Select(p => p.Id)];

    public int Reads { get; private set; }

    public IReadOnlyList<ProcessRecord> Read()
    {
        lock (_running)
        {
            Reads++;
            if (IsUnreadable)
                throw new InvalidOperationException("The processes could not be read.");
            return [.. _running];
        }
    }

    public IReadOnlyDictionary<ProcessKey, KillResult> Kill(IReadOnlyList<ProcessKey> processes)
    {
        if (IsStubborn)
            return processes.ToDictionary(process => process, _ => KillResult.StillRunning);
        foreach (ProcessKey process in processes)
            End(process.Id);
        return processes.ToDictionary(process => process, _ => KillResult.Killed);
    }

    public string? ProjectAt(string folder) => folder.EndsWith("Burrow", StringComparison.Ordinal) ? "burrow" : folder.Contains("Starfall") ? "starfall" : null;

    public IReadOnlyList<string> StartFolders(ProcessKey process) => process.Id == 13 ? [@"E:\Games\Burrow"] : [];

    public string? JobProject(ProcessRecord worker) => null;

    public bool KillElevated(IReadOnlyList<ProcessKey> processes) => throw new InvalidOperationException("Nothing here needs elevation.");

    public IReadOnlyList<ProcessKey> StillRunning(IReadOnlyList<ProcessKey> processes, TimeSpan wait) => IsStubborn ? processes : [];

    public HeldFiles Read(ProcessKey process, CancellationToken cancellationToken) =>
        new([@"E:\Games\Starfall\Saved\Logs\Starfall.log", @"E:\Games\Starfall\Binaries\Win64\UnrealEditor-Starfall.dll"]);
}

/// <summary>Finds no games.</summary>
internal sealed class NoGames : IGameFinder
{
    public Engine? EngineOf(string programPath, IReadOnlyList<string> projectFolders) => null;
}

/// <summary>A PC in the middle of a working day, for the demo and the pictures.</summary>
internal static class BusyMachine
{
    private const long Mb = 1024 * 1024;

    public static PretendMachine Create(DateTimeOffset now)
    {
        PretendMachine machine = new(now);
        machine.Add(5, "pwsh.exe", upMinutes: 600);
        machine.Add(10, "UnrealEditor.exe", 5, @"UnrealEditor.exe ""E:\Games\Starfall\Starfall.uproject""", 134,
            process => process with { Memory = 6120 * Mb, GpuMemory = 3480 * Mb, Handles = 5210, Threads = 212, Ports = ["1985", "6776/udp"] });
        machine.Add(11, "ShaderCompileWorker.exe", 10, null, 3, process => process with { Memory = 212 * Mb, Handles = 240, Threads = 9 });
        machine.Add(12, "zenserver.exe", 10, null, 133, process => process with { Memory = 388 * Mb, Handles = 900, Threads = 60, Ports = ["8558"] });
        machine.Add(13, "ShaderCompileWorker.exe", 4000, null, 95, process => process with { Memory = 79 * Mb, Handles = 233, Threads = 7 });
        machine.Add(14, "UnrealEditor-Cmd.exe", 4001, @"UnrealEditor-Cmd.exe ""E:\Games\Starfall\Starfall.uproject"" -run=Cook -unattended", 48,
            process => process with { Memory = 2210 * Mb, Handles = 1804, Threads = 88 });
        machine.Add(20, "Unity.exe", 5, @"Unity.exe -projectPath E:\Games\Burrow", 20, process => process with { Memory = 2890 * Mb, GpuMemory = 940 * Mb, Handles = 3120, Threads = 141 });
        machine.Add(30, "dotnet.exe", 5, "dotnet run", 5, process => process with { Memory = 164 * Mb, Handles = 512, Threads = 24, Ports = ["5000"] });
        return machine;
    }
}
