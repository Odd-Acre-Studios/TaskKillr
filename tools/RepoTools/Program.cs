namespace RepoTools;

public static class Program
{
    public static int Main(string[] args) => Run(args, new Dictionary<string, Func<string[], int>>
    {
        ["setup"] = options => Setup.Run(Repo.FindRoot(), options, Console.Out),
        ["release-check"] = options => ReleaseCheck.Run(Repo.FindRoot(), options, Console.Out),
        ["bump-version"] = options => BumpVersion.Run(Repo.FindRoot(), options, Console.Out),
    });

    /// <summary>Runs the command that the first word names. What went wrong is told in one line.</summary>
    public static int Run(string[] args, IReadOnlyDictionary<string, Func<string[], int>> commands)
    {
        // The scripts that read this expect the same line endings on every computer.
        Console.Out.NewLine = "\n";
        Console.Error.NewLine = "\n";
        if (args.Length == 0 || !commands.TryGetValue(args[0], out Func<string[], int>? command))
        {
            Console.Error.WriteLine("error: say what to do: " + string.Join(", ", commands.Keys));
            return 1;
        }
        try
        {
            return command(args[1..]);
        }
        catch (Exception error) when (error is Problem or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("error: " + error.Message);
            return 1;
        }
    }
}
