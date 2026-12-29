using System.Collections.Concurrent;
using System.Runtime.InteropServices;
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

    public string? ProjectAt(string folder) => _names.GetOrAdd(Windows(folder), Name);

    // The repository's name, since that's where an agent works; without one, the engine project's.
    private static string? Name(string folder)
    {
        string? project = null;
        try
        {
            if (!Path.IsPathFullyQualified(folder))
                return null;
            var at = new DirectoryInfo(folder);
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

        var folders = new List<string>();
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
