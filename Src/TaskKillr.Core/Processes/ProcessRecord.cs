namespace TaskKillr.Core.Processes;

/// <summary>
/// One process for certain. Windows reuses process ids, so an id alone can mean a different program a moment later;
/// the id with its start time (a Windows file time) never does. Everything that kills goes by this.
/// </summary>
public readonly record struct ProcessKey(int Id, long Started)
{
    public DateTime StartedUtc => DateTime.FromFileTimeUtc(Started);
}

/// <summary>A process as Windows describes it at one moment. Path and command line are null when Windows won't say.</summary>
public sealed record ProcessRecord(ProcessKey Key, int ParentId, string Name)
{
    public string? Path { get; init; }
    public string? CommandLine { get; init; }
    public TimeSpan CpuTime { get; init; }

    /// <summary>Memory only this process uses, as Task Manager's Memory column shows it.</summary>
    public long Memory { get; init; }
    public long GpuMemory { get; init; }
    public int Handles { get; init; }
    public int Threads { get; init; }

    /// <summary>What it listens on: "8558", or "7777/udp".</summary>
    public IReadOnlyList<string> Ports { get; init; } = [];

    public int Id => Key.Id;
}

/// <summary>Reads every process on the machine.</summary>
public interface IProcessSource
{
    IReadOnlyList<ProcessRecord> Read();
}

/// <summary>Recognizes a game by the project folder its program is in, and a .NET app by its repository.</summary>
public interface IGameFinder
{
    Engine? EngineOf(string programPath, IReadOnlyList<string> projectFolders);
}

/// <summary>Names the project a process was started for.</summary>
public interface IProjectFinder
{
    /// <summary>The project a folder is in, or null.</summary>
    string? ProjectAt(string folder);

    /// <summary>Where a process was started from, best clue first. Only asked about processes that are listed, and what started them.</summary>
    IReadOnlyList<string> StartFolders(ProcessKey process);

    /// <summary>The repository a GitHub Actions runner's worker is running a job for, or null.</summary>
    string? JobProject(ProcessRecord worker);
}

/// <param name="Files">Open files first, then loaded libraries; Windows' own are left out.</param>
/// <param name="Note">Why the list may be incomplete, or null.</param>
public sealed record HeldFiles(IReadOnlyList<string> Files, string? Note = null);

/// <summary>Lists the files a process has open or loaded.</summary>
public interface IHeldFilesReader
{
    HeldFiles Read(ProcessKey process, CancellationToken cancellationToken);
}
