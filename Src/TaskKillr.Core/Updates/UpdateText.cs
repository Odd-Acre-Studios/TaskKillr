namespace TaskKillr.Core.Updates;

/// <summary>What the "This app" card says about updates, and which of its buttons apply.</summary>
public sealed record UpdateText(string Text, bool CanCheck = false, bool CanInstall = false)
{
    public static UpdateText For(UpdateState state) => state.Status switch
    {
        UpdateStatus.Off => new("This copy isn't installed, so it doesn't update."),
        UpdateStatus.Waiting => new("Looks for a new version soon after the start, then every hour.", CanCheck: true),
        UpdateStatus.Checking => new("Looking for a new version..."),
        UpdateStatus.UpToDate => new("This is the newest version.", CanCheck: true),
        UpdateStatus.Downloading => new($"Downloading version {state.Version}... {state.Percent}%"),
        UpdateStatus.Ready => new($"Version {state.Version} is ready. It installs when you quit, or right now.", CanInstall: true),
        UpdateStatus.Failed => new("Looking for a new version didn't work. It tries again within the hour.", CanCheck: true),
        _ => new(""),
    };
}

/// <summary>An updater for copies that never update, such as the demo.</summary>
public sealed class NoUpdater : IUpdater
{
    public bool IsInstalled => false;

    public Task<string?> CheckAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken) => Task.CompletedTask;

    public void InstallAfterExit(bool restart)
    {
    }
}
