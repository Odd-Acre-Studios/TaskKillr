using System.Globalization;

namespace TaskKillr.Core.Processes;

/// <summary>How numbers read in the list.</summary>
public static class Format
{
    public static string Bytes(long bytes) => bytes switch
    {
        <= 0 => "-",
        < 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{Math.Max(1, bytes / 1024)} KB"),
        < 1024L * 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024):0} MB"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024 * 1024):0.0} GB"),
    };

    public static string Uptime(TimeSpan up) => up switch
    {
        { TotalSeconds: < 60 } => $"{Math.Max(0, (int)up.TotalSeconds)}s",
        { TotalMinutes: < 60 } => $"{up.Minutes}m {up.Seconds}s",
        { TotalHours: < 24 } => $"{up.Hours}h {up.Minutes}m",
        _ => $"{(int)up.TotalDays}d {up.Hours}h",
    };

    public static string Percent(double percent) => percent < 0.05 ? "0%" : string.Create(CultureInfo.InvariantCulture, $"{percent:0.0}%");

    public static string Ports(IReadOnlyList<string> ports) => ports.Count switch
    {
        0 => "-",
        <= 2 => string.Join(", ", ports),
        _ => $"{ports[0]}, {ports[1]} +{ports.Count - 2}",
    };

    /// <summary>A process described in plain text, to paste to the agent that may have started it.</summary>
    public static string ForAgent(TrackedProcess tracked, DateTime nowUtc, Func<string, string> hideSecrets)
    {
        ProcessRecord p = tracked.Process;
        var lines = new List<string>
        {
            $"Process: {p.Name}, PID {p.Id} ({(tracked.Engine == Engine.DotNet ? ".NET" : tracked.Engine)}, {tracked.Identity.What})",
            $"Started by: {tracked.StartedBy}",
            $"Up: {Uptime(nowUtc - p.Key.StartedUtc)} (since {p.Key.StartedUtc:yyyy-MM-dd HH:mm:ss} UTC)",
            $"Using: {Percent(tracked.CpuPercent)} CPU, {Bytes(p.Memory)} memory, {Bytes(p.GpuMemory)} GPU memory, {p.Handles} handles",
        };
        if (tracked.Orphaned)
            lines.Insert(1, "Orphaned: what it depended on has ended, but it is still running.");
        if (tracked.Project is { } project)
            lines.Add("Project: " + project);
        if (p.Ports.Count > 0)
            lines.Add("Listening on: " + string.Join(", ", p.Ports));
        if (p.CommandLine is { } line)
            lines.Add("Command line: " + hideSecrets(line));
        return string.Join(Environment.NewLine, lines);
    }
}
