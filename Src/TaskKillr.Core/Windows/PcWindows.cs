namespace TaskKillr.Core.Windows;

/// <summary>Where the window was on one PC.</summary>
public sealed record PcWindow(string Pc, WindowPlacement Window);

/// <summary>A portable copy moves between PCs with different monitors, so it remembers the window's place on each.</summary>
public static class PcWindows
{
    /// <summary>The PCs used last stay; older ones are forgotten.</summary>
    public const int Kept = 20;

    public static WindowPlacement? On(IReadOnlyList<PcWindow>? places, string pc) => places?.FirstOrDefault(place => Same(place.Pc, pc))?.Window;

    public static IReadOnlyList<PcWindow> With(IReadOnlyList<PcWindow>? places, string pc, WindowPlacement window) =>
        [new(pc, window), .. (places ?? []).Where(place => !Same(place.Pc, pc)).Take(Kept - 1)];

    /// <summary>What can be used of a list read from a file.</summary>
    public static IReadOnlyList<PcWindow>? Checked(IReadOnlyList<PcWindow?>? places)
    {
        if (places is null)
            return null;
        List<PcWindow> usable = [.. places.Where(place => place?.Pc is not null && WindowPlacementRules.Normalize(place.Window) is not null).Take(Kept).Select(place => place!)];
        // The same list when all of it is good: a new one would count as a change, and be saved.
        return usable.Count == places.Count ? (IReadOnlyList<PcWindow>)places! : usable;
    }

    private static bool Same(string one, string other) => one.Equals(other, StringComparison.OrdinalIgnoreCase);
}
