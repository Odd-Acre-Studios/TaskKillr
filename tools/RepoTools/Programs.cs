using System.ComponentModel;
using System.Diagnostics;

namespace RepoTools;

public sealed record Answer(int Code, string Output, string Errors)
{
    public bool Worked => Code == 0;
}

/// <summary>Starts other programs.</summary>
public static class Programs
{
    /// <summary>Runs a program and gives back what it said. One that isn't there is a problem; one that fails is an answer.</summary>
    public static Answer Ask(string program, string folder, params string[] arguments)
    {
        ProcessStartInfo start = new(program, arguments)
        {
            WorkingDirectory = folder,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using Process process = Start(start);
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
        {
            process.Kill(entireProcessTree: true);
            throw new Problem($"{program} {string.Join(' ', arguments)} took more than two minutes, so it was stopped");
        }
        return new Answer(process.ExitCode, output.Result.ReplaceLineEndings("\n"), errors.Result.ReplaceLineEndings("\n"));
    }

    /// <summary>The same for a program that has to work.</summary>
    public static string Need(string program, string folder, params string[] arguments)
    {
        Answer answer = Ask(program, folder, arguments);
        return answer.Worked ? answer.Output : throw new Problem($"{program} {string.Join(' ', arguments)} failed: {(answer.Errors + answer.Output).Trim()}");
    }

    /// <summary>Runs a slow program that has to work, and shows what it says while it does.</summary>
    public static void Show(string program, string folder, params string[] arguments)
    {
        using Process process = Start(new ProcessStartInfo(program, arguments) { WorkingDirectory = folder });
        if (!process.WaitForExit(TimeSpan.FromMinutes(15)))
        {
            process.Kill(entireProcessTree: true);
            throw new Problem($"{program} took more than 15 minutes, so it was stopped");
        }
        if (process.ExitCode != 0)
            throw new Problem($"{program} {string.Join(' ', arguments)} failed");
    }

    private static Process Start(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start)!;
        }
        catch (Win32Exception)
        {
            throw new Problem($"{start.FileName} was not found, or can't be started");
        }
    }
}
