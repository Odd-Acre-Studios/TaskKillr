using TaskKillr.Core.Diagnostics;

namespace TaskKillr.Core.Updates;

/// <summary>Where updates come from: Velopack in the app, a script in tests.</summary>
public interface IUpdater
{
    /// <summary>False for any copy that wasn't installed. Those never update.</summary>
    bool IsInstalled { get; }

    /// <summary>The newer version, or null when this is the newest.</summary>
    Task<string?> CheckAsync(CancellationToken cancellationToken);

    /// <summary>Downloads what the check found, telling the percentage as it goes.</summary>
    Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken);

    /// <summary>Installs the download once this program has ended by itself, and starts the app again if asked.</summary>
    void InstallAfterExit(bool restart);
}

public enum UpdateStatus
{
    Off,
    Waiting,
    Checking,
    UpToDate,
    Downloading,
    Ready,
    Failed,
}

public sealed record UpdateState(UpdateStatus Status, string? Version = null, int Percent = 0);

/// <summary>
/// Checks shortly after the start and then every hour, downloads in the background, and installs when the app quits. Use it from
/// the UI thread; it reports back there.
/// </summary>
public sealed class UpdateService(IUpdater updater, TimeProvider time, DiagLog log) : IDisposable
{
    public static readonly TimeSpan FirstCheck = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);

    private readonly CancellationTokenSource _stop = new();
    private ITimer? _timer;
    private bool _busy;
    private bool _restart;

    public UpdateState State { get; private set; } = new(updater.IsInstalled ? UpdateStatus.Waiting : UpdateStatus.Off);

    public event Action<UpdateState>? Changed;

    /// <summary>The app should close the normal way now, so everything is saved. It comes back by itself.</summary>
    public event Action? QuitRequested;

    public void Start()
    {
        if (State.Status == UpdateStatus.Off)
        {
            log.UpdatesOff();
            return;
        }
        SynchronizationContext? ui = SynchronizationContext.Current;
        _timer = time.CreateTimer(_ => Post(ui, () => _ = CheckAsync()), null, FirstCheck, CheckEvery);
    }

    /// <summary>Checks now and downloads what it finds. Does nothing while busy or once an update is ready.</summary>
    public async Task CheckAsync()
    {
        if (_busy || State.Status is UpdateStatus.Off or UpdateStatus.Ready || _stop.IsCancellationRequested)
            return;
        _busy = true;
        try
        {
            Set(new UpdateState(UpdateStatus.Checking));
            if (await updater.CheckAsync(_stop.Token) is not { } version)
            {
                Set(new UpdateState(UpdateStatus.UpToDate));
                return;
            }
            log.UpdateFound(version);
            Set(new UpdateState(UpdateStatus.Downloading, version));
            SynchronizationContext? ui = SynchronizationContext.Current;
            await updater.DownloadAsync(percent => Post(ui, () => ShowProgress(version, percent)), _stop.Token);
            Set(new UpdateState(UpdateStatus.Ready, version));
            log.UpdateReady(version);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            // The app is closing.
        }
        catch (Exception error)
        {
            log.UpdateFailed(error);
            Set(new UpdateState(UpdateStatus.Failed));
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Closes the app, installs the update and starts it again. Does nothing unless one is ready.</summary>
    public void RestartAndInstall()
    {
        if (State.Status != UpdateStatus.Ready)
            return;
        log.UpdateInstalling(State.Version!);
        _restart = true;
        QuitRequested?.Invoke();
    }

    /// <summary>Call it last, when the app is closing: a downloaded update installs after that.</summary>
    public void OnQuit()
    {
        if (State.Status == UpdateStatus.Ready)
            updater.InstallAfterExit(_restart);
    }

    /// <summary>Progress can arrive late, and must not undo "ready".</summary>
    private void ShowProgress(string version, int percent)
    {
        if (State.Status == UpdateStatus.Downloading)
            Set(new UpdateState(UpdateStatus.Downloading, version, Math.Clamp(percent, 0, 100)));
    }

    private void Set(UpdateState state)
    {
        if (state == State)
            return;
        State = state;
        Changed?.Invoke(state);
    }

    private static void Post(SynchronizationContext? ui, Action action)
    {
        if (ui is null)
            action();
        else
            ui.Post(_ => action(), null);
    }

    public void Dispose()
    {
        _timer?.Dispose();
        // Not disposed: a check that is still ending reads its token.
        _stop.Cancel();
    }
}
