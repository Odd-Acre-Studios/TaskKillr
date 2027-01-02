using System.Diagnostics;
using TaskKillr.Core;

namespace TaskKillr.Platform;

/// <summary>Opens folders in Explorer and GitHub pages in the browser.</summary>
public sealed class ShellOpen : IShellOpen
{
    public void Folder(string folder)
    {
        Directory.CreateDirectory(folder);
        using Process? explorer = Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder }, UseShellExecute = false });
    }

    public void File(string file)
    {
        // Explorer reads its own command line and wants exactly this shape, quotes included.
        using Process? explorer = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = false });
    }

    /// <summary>Opens a GitHub page. Anything else is refused, because Windows would run whatever the address names.</summary>
    public void GitHub(string address)
    {
        if (!IsGitHub(address))
            return;
        using Process? browser = Process.Start(new ProcessStartInfo(new Uri(address).AbsoluteUri) { UseShellExecute = true });
    }

    internal static bool IsGitHub(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
        && uri.UserInfo.Length == 0 && uri.Host is "github.com" or "cli.github.com";
}
