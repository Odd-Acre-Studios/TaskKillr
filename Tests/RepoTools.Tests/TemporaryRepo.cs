namespace RepoTools.Tests;

/// <summary>A folder with only a version in it, for the commands that read or change one.</summary>
public sealed class TemporaryRepo : IDisposable
{
    public string Folder { get; } = Directory.CreateTempSubdirectory("repo-tools-").FullName;

    public string Props => File.ReadAllText(Path.Combine(Folder, "Directory.Build.props"));

    public static string PropsWith(string version) =>
        $"<Project>\n  <PropertyGroup>\n    <VersionPrefix>{version}</VersionPrefix>\n    <Product>App</Product>\n  </PropertyGroup>\n</Project>\n";

    public void SetVersion(string version) => File.WriteAllText(Path.Combine(Folder, "Directory.Build.props"), PropsWith(version));

    public void Dispose() => Directory.Delete(Folder, recursive: true);
}
