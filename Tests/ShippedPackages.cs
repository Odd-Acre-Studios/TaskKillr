using System.Text.Json;

namespace TaskKillr.Tests;

/// <summary>Compares what a program ships with THIRD-PARTY-NOTICES.md. Used by the tests of the app and of the command line.</summary>
internal static class ShippedPackages
{
    public static string Notices => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.md"));

    /// <summary>The packages with a file in the built program, from its list of dependencies (.deps.json).</summary>
    public static List<string> Of(string program)
    {
        using JsonDocument list = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, program + ".deps.json")));
        string target = list.RootElement.GetProperty("runtimeTarget").GetProperty("name").GetString()!;
        JsonElement libraries = list.RootElement.GetProperty("libraries");
        return [.. list.RootElement.GetProperty("targets").GetProperty(target).EnumerateObject()
            .Where(item => libraries.GetProperty(item.Name).GetProperty("type").GetString() != "project" && HasFiles(item.Value))
            .Select(item => item.Name.Split('/')[0].Replace("runtimepack.", ""))];
    }

    /// <summary>The ones the notices don't name.</summary>
    public static IEnumerable<string> Unlisted(string program) => Of(program).Where(name => !Notices.Contains($"`{name}`"));

    private static bool HasFiles(JsonElement package) =>
        package.TryGetProperty("runtime", out _) || package.TryGetProperty("native", out _)
        || (package.TryGetProperty("runtimeTargets", out JsonElement files) && files.EnumerateObject().Any(file => file.Value.GetProperty("rid").GetString()!.StartsWith("win")));
}
