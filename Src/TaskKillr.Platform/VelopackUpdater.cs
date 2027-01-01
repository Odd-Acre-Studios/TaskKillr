using System.Reflection;
using TaskKillr.Core.Updates;
using Velopack;
using Velopack.Sources;

namespace TaskKillr.Platform;

/// <summary>
/// <see cref="IUpdater"/> on Velopack, reading public GitHub releases (so no token). The repository's address is stamped
/// in by the release job in ci.yml (UpdateRepositoryUrl in the csproj); a build without one has no updates.
/// </summary>
public sealed class VelopackUpdater : IUpdater
{
    private readonly UpdateManager? _manager;
    private UpdateInfo? _found;

    public VelopackUpdater()
    {
        if (ReleasesUrl is not { } url)
            return;
        try
        {
            _manager = new UpdateManager(new GithubSource(url, accessToken: null, prerelease: false));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException)
        {
            _manager = null; // the app runs without updates
        }
    }

    public static string? ReleasesUrl { get; } = typeof(VelopackUpdater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "UpdateRepositoryUrl")?.Value;

    public bool IsInstalled => _manager?.IsInstalled ?? false;

    /// <summary>Whether this process is the installed copy (no network). Every other run is a dev copy with its own data.</summary>
    public static bool IsRunningInstalled() => new VelopackUpdater().IsInstalled;

    public async Task<string?> CheckAsync(CancellationToken cancellationToken)
    {
        if (_manager is null)
            return null;
        cancellationToken.ThrowIfCancellationRequested();
        _found = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
        return _found?.TargetFullRelease.Version.ToString();
    }

    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken) =>
        _manager is null || _found is null
            ? Task.CompletedTask
            : _manager.DownloadUpdatesAsync(_found, progress, cancellationToken);

    public void ApplyAndRestart()
    {
        if (_manager is not null && _found is not null)
            _manager.ApplyUpdatesAndRestart(_found.TargetFullRelease);
    }

    public void ApplyOnExit()
    {
        if (_manager is not null && _found is not null)
            _manager.WaitExitThenApplyUpdates(_found.TargetFullRelease, silent: true, restart: false);
    }
}
