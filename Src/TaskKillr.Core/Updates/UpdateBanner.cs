namespace TaskKillr.Core.Updates;

public enum UpdateBannerTone
{
    /// <summary>Blue: found or downloading.</summary>
    Info,

    /// <summary>Green, with "Restart &amp; install".</summary>
    Ready,

    /// <summary>Amber: the check failed.</summary>
    Warn,
}

/// <summary>The thin banner at the top of the main window; null hides it.</summary>
public sealed record UpdateBanner(string Text, UpdateBannerTone Tone)
{
    public bool ShowInstall => Tone == UpdateBannerTone.Ready;

    public static UpdateBanner? From(UpdateState state)
    {
        return state.Status switch
        {
            UpdateStatus.Downloading => new UpdateBanner($"Downloading update... {state.Percent}%", UpdateBannerTone.Info),
            UpdateStatus.Ready => new UpdateBanner($"Update v{state.Version} ready to install.", UpdateBannerTone.Ready),
            UpdateStatus.Failed => new UpdateBanner("Update check failed - will retry later.", UpdateBannerTone.Warn),
            _ => null,
        };
    }
}
