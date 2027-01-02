using TaskKillr.Core;

namespace TaskKillr.Platform;

/// <summary>Settings kept where version 0.2.1 and earlier had them.</summary>
public static class EarlierData
{
    /// <summary>
    /// A portable copy used to share the installed copy's settings, and now keeps its own beside the program. The first time, it
    /// takes the shared ones along. They stay where they are too, for an installed copy.
    /// </summary>
    public static void BringAlong(Copy copy, AppPaths now, AppPaths earlier)
    {
        if (copy != Copy.Portable || File.Exists(now.Settings) || !File.Exists(earlier.Settings))
            return;
        Directory.CreateDirectory(now.Root);
        File.Copy(earlier.Settings, now.Settings);
    }
}
