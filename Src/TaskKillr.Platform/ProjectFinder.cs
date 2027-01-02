using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using TaskKillr.Core.Processes;

namespace TaskKillr.Platform;

/// <summary>Names projects from folders, and reads the folders a process was started from.</summary>
/// <remarks>
/// A process keeps its working directory and the PWD its shell gave it for good, so even one whose parent has long gone
/// still says where it was launched. Of its environment only PWD is kept; the rest can hold secrets.
/// </remarks>
public sealed unsafe class ProjectFinder : IProjectFinder
{
    private const uint ReadMemory = 0x0010;
    private const int MaxDepth = 16;
    private const int MaxEnvironment = 1024 * 1024;

    private readonly ConcurrentDictionary<string, string?> _names = new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<ProcessKey, string> _jobs = new();

    /// <remarks>
    /// A runner service has its own account, so its jobs' command lines and folders can't be read. But as each job starts,
    /// the runner writes _work/_PipelineMapping/owner/repository/PipelineFolder.json, and it runs one job at a time: the
    /// first one written after the worker started is that worker's. Nothing else of the runner's is read but its work folder.
    /// </remarks>
    public string? JobProject(ProcessRecord worker)
    {
        if (_jobs.TryGetValue(worker.Key, out string? known))
            return known;
        try
        {
            // The program is in the runner's bin folder, or bin.<version> once it has updated itself.
            if (Path.GetDirectoryName(Path.GetDirectoryName(worker.Path)) is not { Length: > 0 } runner)
                return null;
            DirectoryInfo mappings = new DirectoryInfo(Path.Combine(runner, WorkFolder(runner), "_PipelineMapping"));
            if (!mappings.Exists)
                return null;
            FileInfo? job = mappings.EnumerateFiles("PipelineFolder.json", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2 })
                .Where(f => f.LastWriteTimeUtc >= worker.Key.StartedUtc).MinBy(f => f.LastWriteTimeUtc);
            if (job?.Directory?.Name is not { } repository)
                return null; // not written yet: ask again next time
            return _jobs[worker.Key] = repository;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static string WorkFolder(string runner)
    {
        try
        {
            using JsonDocument settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(runner, ".runner")));
            if (settings.RootElement.TryGetProperty("workFolder", out JsonElement folder) && folder.GetString() is { Length: > 0 } name)
                return name;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // The usual name, then.
        }
        return "_work";
    }

    public string? ProjectAt(string folder) => _names.GetOrAdd(Windows(folder), Name);

    // The repository's name, since that's where an agent works; without one, the engine project's.
    private static string? Name(string folder)
    {
        string? project = null;
        try
        {
            if (!Path.IsPathFullyQualified(folder))
                return null;
            DirectoryInfo at = new DirectoryInfo(folder);
            for (int depth = 0; at?.Parent is not null && depth < MaxDepth; depth++, at = at.Parent)
            {
                if (!at.Exists)
                    continue;
                if (Directory.Exists(Path.Combine(at.FullName, "Engine", "Binaries")))
                    return project; // an engine built from source is a repository too, but nobody's project
                string git = Path.Combine(at.FullName, ".git");
                if (Directory.Exists(git) || File.Exists(git)) // a file in a worktree
                    return at.Name;
                project ??= at.EnumerateFiles("*.uproject").Select(f => Path.GetFileNameWithoutExtension(f.Name)).FirstOrDefault()
                    ?? (File.Exists(Path.Combine(at.FullName, "ProjectSettings", "ProjectVersion.txt")) || File.Exists(Path.Combine(at.FullName, "project.godot"))
                        ? at.Name : null);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Not readable: no name for it.
        }
        return project;
    }

    // Git Bash can write E:\work as /e/work.
    private static string Windows(string folder) =>
        folder.Length >= 3 && folder[0] == '/' && char.IsAsciiLetter(folder[1]) && folder[2] == '/' ? $"{folder[1]}:{folder[2..]}" : folder;

    public IReadOnlyList<string> StartFolders(ProcessKey key)
    {
        using SafeProcessHandle process = Native.OpenProcess(Native.QueryInformation | ReadMemory, false, key.Id);
        if (process.IsInvalid || !Native.GetProcessTimes(process, out long created, out _, out _, out _) || created != key.Started)
            return [];

        // PROCESS_BASIC_INFORMATION, then the 64-bit PEB and its RTL_USER_PROCESS_PARAMETERS.
        nint* basic = stackalloc nint[6];
        if (Native.NtQueryInformationProcess(process, 0, basic, 6 * sizeof(nint), out _) != 0
            || !Read(process, basic[1] + 0x20, out nint parameters)
            || !Read(process, parameters + 0x38, out ushort length) || !Read(process, parameters + 0x40, out nint directory))
            return [];

        List<string> folders = new List<string>();
        if (Text(process, directory, length) is { Length: > 0 } working)
            folders.Add(working);
        if (Read(process, parameters + 0x80, out nint environment) && Read(process, parameters + 0x3F0, out nint size) && size is > 0 and <= MaxEnvironment
            && Text(process, environment, (int)size) is { } all)
        {
            foreach (Range range in all.AsSpan().Split('\0'))
            {
                ReadOnlySpan<char> variable = all.AsSpan(range);
                if (variable.StartsWith("PWD=", StringComparison.OrdinalIgnoreCase))
                {
                    folders.Add(variable[4..].ToString());
                    break;
                }
            }
        }
        return folders;
    }

    private static bool Read<T>(SafeProcessHandle process, nint at, out T value) where T : unmanaged
    {
        fixed (T* to = &value)
            return Native.ReadProcessMemory(process, at, to, sizeof(T), out nint read) && read == sizeof(T);
    }

    private static string? Text(SafeProcessHandle process, nint at, int bytes)
    {
        char[] text = new char[bytes / sizeof(char)];
        fixed (char* to = text)
            return Native.ReadProcessMemory(process, at, to, text.Length * sizeof(char), out _) ? new string(text) : null;
    }
}
