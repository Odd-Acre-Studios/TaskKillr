using System.Text.RegularExpressions;

namespace RepoTools;

/// <summary>The repo this program is in, and the version its app is at.</summary>
public static partial class Repo
{
    private const string Props = "Directory.Build.props";

    /// <summary>The folder above this program that has global.json.</summary>
    public static string FindRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "global.json")))
            folder = folder.Parent;
        return folder?.FullName ?? throw new Problem("the repo wasn't found above " + AppContext.BaseDirectory);
    }

    /// <summary>The app's version. Anything but three plain numbers is a mistake in the file.</summary>
    public static Version ReadVersion(string root)
    {
        string text = VersionElement().Match(File.ReadAllText(Path.Combine(root, Props))).Groups["version"].Value;
        return ThreeNumbers().IsMatch(text) && Version.TryParse(text, out Version? version)
            ? version
            : throw new Problem($"the version in {Props} is '{text}', not three numbers such as 1.2.3");
    }

    /// <summary>Changes the version and nothing else in the file.</summary>
    public static void WriteVersion(string root, Version version)
    {
        string path = Path.Combine(root, Props);
        File.WriteAllText(path, VersionElement().Replace(File.ReadAllText(path), $"<VersionPrefix>{version}</VersionPrefix>", 1));
    }

    [GeneratedRegex("<VersionPrefix>(?<version>.*?)</VersionPrefix>")]
    private static partial Regex VersionElement();

    [GeneratedRegex(@"^(0|[1-9][0-9]*)(\.(0|[1-9][0-9]*)){2}\z")]
    private static partial Regex ThreeNumbers();
}
