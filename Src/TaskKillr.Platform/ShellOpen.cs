using System.Diagnostics;

namespace TaskKillr.Platform;

/// <summary>Shows things in Explorer and GitHub pages in the browser.</summary>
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

    /// <summary>Opens a GitHub page. Anything else is ignored: the address comes from outside, and Windows would run whatever it names.</summary>
    public static void GitHub(string url)
    {
        if (!IsGitHub(url))
            return;
        using Process? browser = Process.Start(new ProcessStartInfo(new Uri(url).AbsoluteUri) { UseShellExecute = true });
    }

    internal static bool IsGitHub(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? address) && address.Scheme == Uri.UriSchemeHttps && address.IsDefaultPort
        && address.UserInfo.Length == 0 && address.Host is "github.com" or "cli.github.com";
}
