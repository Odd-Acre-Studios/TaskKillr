namespace RepoTools;

/// <summary>What GitHub Actions says about the run. On a person's computer all of it is empty.</summary>
public sealed record CiRun(bool InCi, string? Event = null, string? Branch = null, string? Repository = null, string? OutputFile = null)
{
    public static CiRun Current { get; } = new(
        Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
        Environment.GetEnvironmentVariable("GITHUB_EVENT_NAME"),
        Environment.GetEnvironmentVariable("GITHUB_REF"),
        Environment.GetEnvironmentVariable("GITHUB_REPOSITORY"),
        Environment.GetEnvironmentVariable("GITHUB_OUTPUT"));

    public bool MayRelease => !InCi || (Branch == "refs/heads/main" && Event is "push" or "workflow_dispatch");
}

/// <summary>Says whether the app's version still has to be released. A question that stays open is a problem, never "not released yet".</summary>
public static class ReleaseCheck
{
    public static int Run(string root, string[] options, TextWriter output) =>
        Run(root, options, output, CiRun.Current, arguments => Programs.Ask("gh", root, arguments));

    public static int Run(string root, string[] options, TextWriter output, CiRun run, Func<string[], Answer> gitHub)
    {
        if (options.Length > 0)
            throw Problem.UnknownOption(options[0], "./Scripts/release-check.sh");
        Version version = Repo.ReadVersion(root);
        (bool release, string why) = Decide(version, run, gitHub);
        output.WriteLine(why);
        if (!string.IsNullOrEmpty(run.OutputFile))
            File.AppendAllText(run.OutputFile, $"version={version}\nrelease={(release ? "true" : "false")}\n");
        return 0;
    }

    private static (bool Release, string Why) Decide(Version version, CiRun run, Func<string[], Answer> gitHub)
    {
        if (version == new Version(0, 0, 0))
            return (false, "The version is 0.0.0: nothing is meant to be released yet.");
        if (!run.MayRelease)
            return (false, $"Only main releases, and this is {run.Event} on {run.Branch}.");

        string repository = string.IsNullOrEmpty(run.Repository) ? Ask("which repo this is", "repo", "view", "--json", "nameWithOwner", "--jq", ".nameWithOwner") : run.Repository;
        // Asked first, so that a 404 below can only mean the release.
        string visibility = Ask("about " + repository, "api", $"repos/{repository}", "--jq", ".visibility");

        Answer release = gitHub(["api", $"repos/{repository}/releases/tags/v{version}", "--jq", ".tag_name"]);
        if (release.Worked)
        {
            return release.Output.Trim() == $"v{version}"
                ? (false, $"Version {version} is already released.")
                : throw new Problem($"GitHub answered something else than the release v{version}: {release.Output.Trim()}");
        }
        if (!release.Errors.Contains("(HTTP 404)"))
            throw new Problem($"GitHub didn't say whether v{version} is released, so nothing is decided: {release.Errors.Trim()}");
        return visibility == "public"
            ? (true, $"Version {version} isn't released yet.")
            : throw new Problem($"version {version} isn't released, but {repository} is {visibility}: installed copies couldn't read its releases. Make it public first.");

        string Ask(string what, params string[] arguments)
        {
            Answer answer = gitHub(arguments);
            return answer.Worked && answer.Output.Trim().Length > 0
                ? answer.Output.Trim()
                : throw new Problem($"GitHub didn't answer {what}, so nothing is decided: {answer.Errors.Trim()}");
        }
    }
}
