using System.Diagnostics;

namespace TaskKillr.Core.Tests;

/// <summary>This repository's own files, for the tests that guard them.</summary>
internal static class Repository
{
    public static string Root { get; } = FindRoot();

    public static string Read(string path) => File.ReadAllText(Path.Combine(Root, path)).ReplaceLineEndings("\n");

    /// <summary>Every file git has or would take in, except what others wrote.</summary>
    public static IReadOnlyList<string> OwnFiles()
    {
        (int code, string output) = Run("git", "-c", "core.quotepath=off", "ls-files", "--cached", "--others", "--exclude-standard");
        code.Should().Be(0, output);
        return [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Distinct()
            .Where(file => !file.StartsWith("Notices/") && !file.EndsWith("-OFL.txt"))
            .Where(file => Path.GetExtension(file) is not (".png" or ".ico" or ".ttf"))
            .Where(file => File.Exists(Path.Combine(Root, file)))];
    }

    /// <summary>The scripts and hooks that git doesn't hold as runnable.</summary>
    public static IReadOnlyList<string> NotRunnable()
    {
        (int code, string output) = Run("git", "ls-files", "--stage", "Scripts/*.sh", ".githooks");
        code.Should().Be(0, output);
        output.Should().Contain("Scripts/");
        return [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(line => !line.StartsWith("100755")).Select(line => line.Split('\t')[1])];
    }

    private static (int Code, string Output) Run(string program, params string[] arguments)
    {
        ProcessStartInfo start = new(program, arguments)
        {
            WorkingDirectory = Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromSeconds(60)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{program} {string.Join(' ', arguments)} took more than a minute");
        }
        return (process.ExitCode, (output.Result + errors.Result).ReplaceLineEndings("\n"));
    }

    private static string FindRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "parts.txt")))
            folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("The repository wasn't found above " + AppContext.BaseDirectory);
    }
}
