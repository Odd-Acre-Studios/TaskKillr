namespace TaskKillr.App.Screens;

/// <summary><c>--screenshot folder</c>: saves a picture of every screen in every state, and ends. Nothing shows on the screen.</summary>
internal static class Screenshots
{
    /// <summary>The program's exit code: 0 when every picture was made.</summary>
    public static int Run(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || folder.StartsWith("--", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("--screenshot needs a folder to save the pictures in.");
            return 1;
        }
        Directory.CreateDirectory(folder);
        Stage.BuildAvaloniaApp().SetupWithoutStarting();
        int failed = 0;
        for (int i = 0; i < ScreenState.All.Count; i++)
        {
            try
            {
                Save(ScreenState.All[i], Path.Combine(folder, $"{i + 1:00}-{ScreenState.All[i].Name}.png"));
            }
            catch (Exception error)
            {
                failed++;
                Console.Error.WriteLine($"{ScreenState.All[i].Name}: {error}");
            }
        }
        Console.WriteLine($"{ScreenState.All.Count - failed} of {ScreenState.All.Count} pictures saved in {Path.GetFullPath(folder)}");
        return failed == 0 ? 0 : 1;
    }

    private static void Save(ScreenState state, string path)
    {
        using Stage stage = new(state.Setup);
        state.Arrange?.Invoke(stage);
        stage.Shoot(path);
    }
}
