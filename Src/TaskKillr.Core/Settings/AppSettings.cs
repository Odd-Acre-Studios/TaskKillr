using TaskKillr.Core.Windows;

namespace TaskKillr.Core.Settings;

public enum SortColumn
{
    Name,
    Id,
    Cpu,
    Memory,
    GpuMemory,
    Handles,
    Threads,
    Ports,
    Uptime,
    Project,
}

/// <summary>What TaskKillr remembers between runs: <c>settings.json</c>, readable and editable by hand.</summary>
public sealed record AppSettings : ISettings<AppSettings>
{
    public static readonly AppSettings Default = new();

    public static readonly IReadOnlyList<int> RefreshChoices = [2, 30, 60];

    public static int CurrentVersion => 1;

    /// <summary>Files written by 0.2.1 and earlier have none, and are the same as version 1.</summary>
    public int Version { get; init; } = CurrentVersion;

    /// <summary>Where the window was, on which monitor, and whether it was maximized.</summary>
    public WindowPlacement? Window { get; init; }

    /// <summary>Where the window of a portable copy was, on each PC it ran on.</summary>
    public IReadOnlyList<PcWindow>? WindowOnPcs { get; init; }

    /// <summary>The page last open, by its title, so it survives pages being added or moved.</summary>
    public string? OpenPage { get; init; }

    public int RefreshSeconds { get; init; } = 60;

    public SortColumn SortBy { get; init; } = SortColumn.Uptime;

    public bool SortDescending { get; init; } = true;

    /// <summary>Whether running games are listed, or only development tools.</summary>
    public bool ShowGames { get; init; } = true;

    /// <summary>Folders whose programs count as your games even without a project file beside them (exported builds).</summary>
    public IReadOnlyList<string> ProjectFolders { get; init; } = [];

    /// <summary>More programs for the Global page, by name.</summary>
    public IReadOnlyList<string> ExtraPrograms { get; init; } = [];

    /// <summary>Whether the GitHub runners panel is there at all.</summary>
    public bool ShowRunners { get; init; } = true;

    /// <summary>Whether that panel is open, or only its heading shows.</summary>
    public bool RunnersOpen { get; init; } = true;

    /// <summary>How tall its lists are, as dragged.</summary>
    public double RunnersHeight { get; init; } = 192;

    /// <summary>How wide the runners are, beside the runs.</summary>
    public double RunnersWidth { get; init; } = 300;

    /// <summary>The same settings with anything out of range put back to its default.</summary>
    public AppSettings Checked() => this with
    {
        Version = CurrentVersion,
        Window = WindowPlacementRules.Normalize(Window),
        WindowOnPcs = PcWindows.Checked(WindowOnPcs),
        RefreshSeconds = RefreshChoices.Contains(RefreshSeconds) ? RefreshSeconds : Default.RefreshSeconds,
        SortBy = Enum.IsDefined(SortBy) ? SortBy : Default.SortBy,
        RunnersHeight = RunnersHeight is >= 96 and <= 4000 ? RunnersHeight : Default.RunnersHeight,
        RunnersWidth = RunnersWidth is >= 180 and <= 4000 ? RunnersWidth : Default.RunnersWidth,
        ProjectFolders = ProjectFolders ?? [],
        ExtraPrograms = ExtraPrograms ?? [],
    };
}
