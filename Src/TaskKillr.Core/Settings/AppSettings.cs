using System.Text.Json;
using System.Text.Json.Serialization;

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

public interface ISettingsStore
{
    AppSettings Load();

    /// <summary>False if the disk refused.</summary>
    bool Save(AppSettings settings);
}

/// <summary>What TaskKillr remembers between runs: <c>settings.json</c>, readable and editable by hand.</summary>
public sealed record AppSettings
{
    public static readonly AppSettings Default = new();

    public static readonly IReadOnlyList<int> RefreshChoices = [2, 30, 60];

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Where the window was, on which monitor, and whether it was maximized.</summary>
    public WindowPlacement? Window { get; init; }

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

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>Reads settings; anything unreadable or out of range becomes its default.</summary>
    public static AppSettings FromJson(string json)
    {
        AppSettings read;
        try
        {
            read = JsonSerializer.Deserialize<AppSettings>(json, Options) ?? Default;
        }
        catch (JsonException)
        {
            return Default;
        }
        return read with
        {
            Window = WindowPlacementRules.Normalize(read.Window),
            RefreshSeconds = RefreshChoices.Contains(read.RefreshSeconds) ? read.RefreshSeconds : Default.RefreshSeconds,
            SortBy = Enum.IsDefined(read.SortBy) ? read.SortBy : Default.SortBy,
            RunnersHeight = read.RunnersHeight is >= 96 and <= 4000 ? read.RunnersHeight : Default.RunnersHeight,
            RunnersWidth = read.RunnersWidth is >= 180 and <= 4000 ? read.RunnersWidth : Default.RunnersWidth,
            ProjectFolders = read.ProjectFolders ?? [],
            ExtraPrograms = read.ExtraPrograms ?? [],
        };
    }
}
