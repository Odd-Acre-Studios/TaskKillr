using TaskKillr.Core.Updates;
using Velopack;
using Velopack.Sources;

namespace TaskKillr.Platform;

/// <summary>Updates through Velopack, from the public releases of the app's GitHub repository.</summary>
public sealed class VelopackUpdater : IUpdater
{
    private readonly UpdateManager? _manager;
    private UpdateInfo? _found;

    public VelopackUpdater(string repositoryUrl)
    {
        try
        {
            _manager = new UpdateManager(new GithubSource(repositoryUrl, accessToken: null, prerelease: false));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or IOException or UriFormatException)
        {
            // Not an installed copy, or built without an address. The app runs without updates.
        }
    }

    public bool IsInstalled => _manager?.IsInstalled ?? false;

    public async Task<string?> CheckAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _found = _manager is null ? null : await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
        return _found?.TargetFullRelease.Version.ToString();
    }

    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken) =>
        _manager is null || _found is null ? Task.CompletedTask : _manager.DownloadUpdatesAsync(_found, progress, cancellationToken);

    /// <summary>Never ApplyUpdatesAndRestart: that ends the program on the spot, before anything is saved.</summary>
    public void InstallAfterExit(bool restart)
    {
        if (_manager is not null && _found is not null)
            _manager.WaitExitThenApplyUpdates(_found.TargetFullRelease, silent: !restart, restart: restart);
    }
}
