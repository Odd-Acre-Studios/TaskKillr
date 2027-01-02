using CommunityToolkit.Mvvm.ComponentModel;
using TaskKillr.Core.Processes;

namespace TaskKillr.App.ViewModels;

/// <summary>One process in a list. It stays the same process for good: its numbers change, its identity never does.</summary>
public sealed partial class ProcessRowViewModel : ObservableObject
{
    public ProcessRowViewModel(TrackedProcess tracked, DateTime nowUtc)
    {
        Tracked = tracked;
        Update(tracked, nowUtc);
    }

    public TrackedProcess Tracked { get; private set; }

    public ProcessKey Key => Tracked.Key;
    public string Name => Tracked.Process.Name;
    public int Id => Tracked.Process.Id;
    public string? Path => Tracked.Process.Path;
    public string CommandLine => Tracked.Process.CommandLine ?? "Windows only shows this to an administrator.";
    public bool IsService => Tracked.Identity.Role == ProcessRole.Service;

    [ObservableProperty] public partial string About { get; private set; } = "";
    [ObservableProperty] public partial string Project { get; private set; } = "";
    [ObservableProperty] public partial string StartedBy { get; private set; } = "";
    [ObservableProperty] public partial string Cpu { get; private set; } = "";
    [ObservableProperty] public partial string Memory { get; private set; } = "";
    [ObservableProperty] public partial string GpuMemory { get; private set; } = "";
    [ObservableProperty] public partial int Handles { get; private set; }
    [ObservableProperty] public partial int Threads { get; private set; }
    [ObservableProperty] public partial string Ports { get; private set; } = "";
    [ObservableProperty] public partial string AllPorts { get; private set; } = "";
    [ObservableProperty] public partial string Uptime { get; private set; } = "";

    /// <summary>The numbers a narrow window has no columns for.</summary>
    public string Facts => $"Process {Id}, {Threads} threads, {Handles:N0} handles, {(GpuMemory == "-" ? "no" : GpuMemory)} graphics memory, ports: {AllPorts.ToLowerInvariant()}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOrphaned))]
    public partial bool IsOrphaned { get; private set; }

    /// <summary>A kill of this one is under way (an elevation prompt can keep it so for a while).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanKill))]
    public partial bool IsKilling { get; set; }

    /// <summary>It has ended, and is only still listed because the pointer is over the list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanKill), nameof(ShowOrphaned), nameof(ShowService))]
    public partial bool HasEnded { get; set; }

    // Once it has ended, that's all there is to say about it.
    public bool ShowOrphaned => IsOrphaned && !HasEnded;
    public bool ShowService => IsService && !HasEnded;

    public bool CanKill => !IsKilling && !HasEnded;

    public void Update(TrackedProcess tracked, DateTime nowUtc)
    {
        Tracked = tracked;
        ProcessRecord p = tracked.Process;
        About = tracked.Identity.What;
        Project = tracked.Project ?? ""; // blank when it isn't known, never a guess
        StartedBy = "Started by " + tracked.StartedBy;
        Cpu = Format.Percent(tracked.CpuPercent);
        Memory = Format.Bytes(p.Memory);
        GpuMemory = Format.Bytes(p.GpuMemory);
        Handles = p.Handles;
        Threads = p.Threads;
        Ports = Format.Ports(p.Ports);
        AllPorts = p.Ports.Count == 0 ? "None" : string.Join(", ", p.Ports);
        Uptime = Format.Uptime(nowUtc - p.Key.StartedUtc);
        IsOrphaned = tracked.Orphaned;
        HasEnded = false;
        OnPropertyChanged(nameof(Facts));
        OnPropertyChanged(nameof(CommandLine));
        OnPropertyChanged(nameof(Path));
    }
}
