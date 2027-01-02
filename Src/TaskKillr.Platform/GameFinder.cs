using System.Collections.Concurrent;
using TaskKillr.Core.Processes;

namespace TaskKillr.Platform;

/// <summary>
/// Whether a program is a game being made here: it is inside a project folder of one of the engines, or inside a folder
/// the user named and built like one of their games. Asked for every process on every reading, so answers are kept.
/// </summary>
public sealed class GameFinder : IGameFinder
{
    private const int MaxDepth = 10;

    private readonly ConcurrentDictionary<string, Engine?> _projects = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Engine?> _builds = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _apps = new(StringComparer.OrdinalIgnoreCase);
    private readonly string[] _skip =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
    ];

    public Engine? EngineOf(string programPath, IReadOnlyList<string> projectFolders)
    {
        if (Path.GetDirectoryName(programPath) is not { } folder)
            return null;
        if (projectFolders.Any(f => Inside(programPath, f)) && _builds.GetOrAdd(programPath, BuildEngine) is { } built)
            return built;
        if (_skip.Any(s => Inside(programPath, s)))
            return null;
        return _projects.GetOrAdd(folder, ProjectEngine) ?? (_apps.GetOrAdd(programPath, IsAppInRepository) ? Engine.DotNet : null);
    }

    // A .NET program has its runtime settings beside it. Only ones inside a repository are being worked on; the
    // machine is full of installed ones.
    private static bool IsAppInRepository(string program)
    {
        try
        {
            if (!File.Exists(Path.ChangeExtension(program, ".runtimeconfig.json")))
                return false;
            DirectoryInfo? at = new DirectoryInfo(Path.GetDirectoryName(program)!);
            for (int depth = 0; at is not null && depth < MaxDepth; depth++, at = at.Parent)
            {
                string git = Path.Combine(at.FullName, ".git");
                if (Directory.Exists(git) || File.Exists(git))
                    return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not readable: not one of ours.
        }
        return false;
    }

    private static bool Inside(string path, string folder) =>
        folder.Trim() is { Length: > 0 } f && path.StartsWith(f.Replace('/', '\\').TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    private static Engine? ProjectEngine(string folder)
    {
        try
        {
            DirectoryInfo? at = new DirectoryInfo(folder);
            for (int depth = 0; at is not null && depth < MaxDepth; depth++, at = at.Parent)
            {
                if (at.Parent is not null && at.EnumerateFiles("*.uproject").Any())
                    return Engine.Unreal;
                if (File.Exists(Path.Combine(at.FullName, "ProjectSettings", "ProjectVersion.txt")))
                    return Engine.Unity;
                if (File.Exists(Path.Combine(at.FullName, "project.godot")))
                    return Engine.Godot;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not readable: not a project of ours.
        }
        return null;
    }

    // An exported build has no project file, but each engine leaves its mark beside the program.
    private static Engine? BuildEngine(string program)
    {
        string folder = Path.GetDirectoryName(program)!;
        if (File.Exists(Path.Combine(folder, "UnityPlayer.dll")))
            return Engine.Unity;
        if (File.Exists(Path.ChangeExtension(program, ".pck")))
            return Engine.Godot;
        return Directory.Exists(Path.Combine(folder, "Engine", "Binaries"))
            || folder.EndsWith(@"\Binaries\Win64", StringComparison.OrdinalIgnoreCase) ? Engine.Unreal : null;
    }
}
