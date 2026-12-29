using TaskKillr.Core.Processes;

namespace TaskKillr.Core.Tests;

/// <summary>Processes as Windows would report them.</summary>
internal static class Make
{
    private static readonly long Epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();

    /// <param name="started">Seconds after the machine's first process.</param>
    public static ProcessRecord Process(int id, string name, int parent = 0, string? line = null, string? path = null, int started = 0) =>
        new(new ProcessKey(id, Epoch + TimeSpan.FromSeconds(started).Ticks), parent, name) { CommandLine = line, Path = path };
}

/// <summary>Repositories are the folders ending in "-repo".</summary>
internal sealed class FakeProjects : IProjectFinder
{
    public const int LaunchedFromBurrow = 77;

    public string? ProjectAt(string folder) => folder.Split('/', '\\').FirstOrDefault(f => f.EndsWith("-repo", StringComparison.Ordinal));

    public IReadOnlyList<string> StartFolders(ProcessKey process) =>
        process.Id == LaunchedFromBurrow ? [@"E:\Engine\Binaries\Win64", "E:/work/burrow-repo/Tools"] : [];

    public string? JobProject(ProcessRecord worker) => "job-repo";
}

internal sealed class NoGames : IGameFinder
{
    public Engine? EngineOf(string programPath, IReadOnlyList<string> projectFolders) => null;
}
