using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using TaskKillr.Core.Runners;

namespace TaskKillr.Platform;

/// <summary>
/// GitHub through its own command-line tool, <c>gh</c>, so the user's sign-in stays there. TaskKillr never asks it for
/// the token and never logs what it prints.
/// </summary>
public sealed partial class GhCli : IGitHub
{
    private const string Permission = "admin:org";
    private const int NotSignedIn = 4; // gh's exit code for it
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    private readonly Func<string?> _find;

    public GhCli() : this(() => Find(Environment.GetEnvironmentVariable("PATH"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)))
    {
    }

    internal GhCli(Func<string?> find) => _find = find;

    public async Task<string> GetAsync(string path, CancellationToken cancellationToken) =>
        await RunAsync(["api", "--hostname", "github.com", path], null, Patience, cancellationToken).ConfigureAwait(false);

    public Task ActAsync(RunAction action, string repository, long run, CancellationToken cancellationToken) =>
        RunAsync(ActArguments(action, repository, run), null, Patience, cancellationToken);

    internal static string[] ActArguments(RunAction action, string repository, long run)
    {
        string id = run.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string repo = "github.com/" + repository;
        return action switch
        {
            RunAction.Cancel => ["run", "cancel", id, "--repo", repo],
            RunAction.RerunFailed => ["run", "rerun", id, "--failed", "--repo", repo],
            _ => ["run", "rerun", id, "--repo", repo],
        };
    }

    public Task SignInAsync(bool addPermission, Action<string> showCode, CancellationToken cancellationToken)
    {
        string[] arguments = addPermission
            ? ["auth", "refresh", "--hostname", "github.com", "--clipboard", "--scopes", Permission]
            : ["auth", "login", "--hostname", "github.com", "--web", "--clipboard", "--git-protocol", "https", "--skip-ssh-key", "--scopes", Permission];
        // The code lasts 15 minutes.
        return RunAsync(arguments, line =>
        {
            if (Code().Match(line) is { Success: true } code)
            {
                showCode(code.Value);
                Open("https://github.com/login/device");
            }
        }, TimeSpan.FromMinutes(16), cancellationToken);
    }

    public void Open(string url) => new ShellOpen().GitHub(url);

    /// <summary>
    /// Where gh is: on the PATH, or in its usual folder, since a program doesn't see a PATH changed after it started.
    /// Always a full path, so a gh.exe in some current folder is never run.
    /// </summary>
    internal static string? Find(string? path, string programFiles) =>
        (path ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(f => f.Trim('"'))
            .Append(Path.Combine(programFiles, "GitHub CLI"))
            .Where(Path.IsPathFullyQualified)
            .Select(f => Path.Combine(f, "gh.exe"))
            .FirstOrDefault(File.Exists);

    private async Task<string> RunAsync(string[] arguments, Action<string>? onError, TimeSpan patience, CancellationToken cancellationToken)
    {
        if (_find() is not { } gh)
            throw new GitHubException(GitHubProblem.NotInstalled, "GitHub CLI isn't installed.");
        ProcessStartInfo start = new ProcessStartInfo(gh)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(gh)!, // not whatever repository TaskKillr was started from
            Environment = { ["GH_PROMPT_DISABLED"] = "1", ["GH_NO_UPDATE_NOTIFIER"] = "1", ["NO_COLOR"] = "1" },
        };
        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);

        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stop.CancelAfter(patience);
        using Process process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception)
        {
            throw new GitHubException(GitHubProblem.NotInstalled, "GitHub CLI couldn't be started.");
        }
        try
        {
            process.StandardInput.Close();
            Task<string> output = process.StandardOutput.ReadToEndAsync(stop.Token);
            StringBuilder errors = new StringBuilder();
            while (await process.StandardError.ReadLineAsync(stop.Token).ConfigureAwait(false) is { } line)
            {
                errors.AppendLine(line);
                onError?.Invoke(line);
            }
            string read = await output.ConfigureAwait(false);
            await process.WaitForExitAsync(stop.Token).ConfigureAwait(false);
            return process.ExitCode == 0 ? read : throw Explain(process.ExitCode, errors.ToString());
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception)
            {
                // it ended by itself
            }
            cancellationToken.ThrowIfCancellationRequested();
            throw new GitHubException(GitHubProblem.Unreachable, "GitHub took too long to answer.");
        }
    }

    internal static GitHubException Explain(int exitCode, string errors)
    {
        string text = errors.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "gh failed without saying why.";
        if (exitCode == NotSignedIn || errors.Contains("HTTP 401", StringComparison.Ordinal))
            return new GitHubException(GitHubProblem.SignedOut, "Not signed in to GitHub.");
        if (errors.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
            return new GitHubException(GitHubProblem.Unreachable, "GitHub's hourly request limit is used up.");
        return new GitHubException(errors.Contains("HTTP 403", StringComparison.Ordinal) || errors.Contains("HTTP 404", StringComparison.Ordinal)
            ? GitHubProblem.Refused : GitHubProblem.Unreachable, text);
    }

    [GeneratedRegex(@"\b[A-Z0-9]{4}-[A-Z0-9]{4}\b")]
    private static partial Regex Code();
}
