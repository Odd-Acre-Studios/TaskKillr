namespace RepoTools;

/// <summary>Something the person who ran the script has to know or fix. Its text is shown as it is.</summary>
public sealed class Problem(string message) : Exception(message)
{
    public static Problem UnknownOption(string option, string usage) => new($"unknown option '{option}'. Usage: {usage}");
}
