using System.Security.Cryptography;
using System.Text;
using TaskKillr.Core;
using Velopack.Locators;

namespace TaskKillr.Platform;

/// <summary>Which copy of the app is running, and where its data goes. The app and its command line ask here, so they always agree.</summary>
public sealed class ThisCopy
{
    private ThisCopy(Copy kind, AppPaths paths, string instanceName)
    {
        Kind = kind;
        Paths = paths;
        InstanceName = instanceName;
    }

    public Copy Kind { get; }

    public AppPaths Paths { get; }

    /// <summary>Copies with data of their own run side by side, so each has its own name for "one copy at a time".</summary>
    public string InstanceName { get; }

    public static ThisCopy Find() => Find(VelopackLocator.IsCurrentSet ? VelopackLocator.Current : VelopackLocator.CreateDefaultForPlatform());

    internal static ThisCopy Find(IVelopackLocator locator)
    {
        if (locator.CurrentlyInstalledVersion is null || locator.RootAppDir is not { } root)
            return new(Copy.Dev, AppPaths.ForCurrentUser(dev: true), "TaskKillr.Dev");
        if (!locator.IsPortable)
            return new(Copy.Installed, AppPaths.ForCurrentUser(dev: false), "TaskKillr");

        string place = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)).ToUpperInvariant();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(place)))[..16];
        return new(Copy.Portable, AppPaths.Beside(root), "TaskKillr.Portable." + hash);
    }
}
