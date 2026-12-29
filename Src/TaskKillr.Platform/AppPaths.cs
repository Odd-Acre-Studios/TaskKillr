namespace TaskKillr.Platform;

/// <summary>
/// Where the app keeps its data: <c>%APPDATA%\TaskKillr\App\</c> for the installed copy and <c>%APPDATA%\TaskKillr\Dev\</c>
/// for every other run, so working on TaskKillr never touches the installed one's settings.
/// </summary>
/// <remarks>
/// <b>Never under <c>%LOCALAPPDATA%\TaskKillr</c>.</b> That is Velopack's install folder: the installer refuses to install
/// over an existing one, and uninstalling deletes it whole.
/// </remarks>
public sealed class AppPaths(string root)
{
    public static AppPaths ForCurrentUser(bool dev) => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskKillr", dev ? "Dev" : "App"));

    public string Root { get; } = root;

    public string Settings => Path.Combine(Root, "settings.json");

    public string Logs => Path.Combine(Root, "logs");
}
