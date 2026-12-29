using System.Diagnostics;

namespace TaskKillr.Platform;

/// <summary>Shows things in Explorer.</summary>
public static class ShellOpen
{
    public static void Reveal(string file)
    {
        // Explorer reads its own command line and wants exactly this shape, quotes included.
        using Process? explorer = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = false });
    }

    public static void Folder(string folder)
    {
        Directory.CreateDirectory(folder);
        using Process? explorer = Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder }, UseShellExecute = false });
    }
}
