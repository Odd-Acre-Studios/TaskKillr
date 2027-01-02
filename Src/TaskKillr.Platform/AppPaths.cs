namespace TaskKillr.Platform;

/// <summary>
/// Where the app keeps its data: <c>%APPDATA%\TaskKillr\App</c> for the installed copy, <c>%APPDATA%\TaskKillr\Dev</c> for
/// every other one. A portable copy keeps everything beside the program.
/// </summary>
/// <remarks>Never <c>%LOCALAPPDATA%\TaskKillr</c>: the installer owns that folder, and uninstalling deletes it.</remarks>
public sealed class AppPaths(string root)
{
    /// <summary>The folders of the person running the app.</summary>
    public static AppPaths ForCurrentUser(bool dev) => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskKillr", dev ? "Dev" : "App"));

    /// <summary>For a portable copy: next to the program's folder, which an update replaces.</summary>
    public static AppPaths Beside(string programRoot) => new(Path.Combine(programRoot, "Data"));

    public string Root { get; } = root;

    public string Settings => Path.Combine(Root, "settings.json");

    public string Logs => Path.Combine(Root, "logs");
}
