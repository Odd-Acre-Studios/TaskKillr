namespace RepoTools;

/// <summary>Raises the app's version.</summary>
public static class BumpVersion
{
    private const string Usage = "./Scripts/bump-version.sh [Major|Minor|Patch]";

    public static int Run(string root, string[] options, TextWriter output)
    {
        if (options.Length > 1)
            throw new Problem("too many options. Usage: " + Usage);
        string part = options.ElementAtOrDefault(0) ?? "Patch";
        Version now = Repo.ReadVersion(root);
        Version next = part switch
        {
            "Major" => new Version(now.Major + 1, 0, 0),
            "Minor" => new Version(now.Major, now.Minor + 1, 0),
            "Patch" => new Version(now.Major, now.Minor, now.Build + 1),
            _ => throw Problem.UnknownOption(part, Usage),
        };
        Repo.WriteVersion(root, next);
        output.WriteLine($"{now} -> {next}");
        return 0;
    }
}
