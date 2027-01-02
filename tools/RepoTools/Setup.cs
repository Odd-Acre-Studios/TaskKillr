using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RepoTools;

/// <summary>A program in tools/tools.json, for one kind of computer.</summary>
public sealed record Download(string Tool, string Version, string License, string For, string Address, string Sha256);

/// <summary>Makes a fresh clone ready: the small programs that check the repo, and the commit hook.</summary>
public static partial class Setup
{
    private const string Usage = "./Scripts/setup.sh [--check] [--packaging]";

    public static int Run(string root, string[] options, TextWriter output)
    {
        if (options.FirstOrDefault(option => option is not ("--check" or "--packaging")) is { } unknown)
            throw Problem.UnknownOption(unknown, Usage);
        bool check = options.Contains("--check");
        bool packaging = options.Contains("--packaging");
        if (packaging && !OperatingSystem.IsWindows())
            throw new Problem("--packaging only works on Windows, like pack.sh");

        bool complete = true;
        foreach (Download download in ForThisComputer(File.ReadAllText(Path.Combine(root, "tools", "tools.json"))))
            complete &= GetTool(download, Path.Combine(root, ".tools"), check, output, Fetch, SaysVersion);
        if (packaging)
            complete &= GetVpk(root, check, output);
        complete &= TurnOnHook(root, check, output);
        if (!complete)
            output.WriteLine("Run ./Scripts/setup.sh to get what is missing.");
        return complete ? 0 : 1;
    }

    public static IReadOnlyList<Download> ForThisComputer(string list)
    {
        string computer = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsLinux() ? "linux"
            : !OperatingSystem.IsMacOS() ? throw new Problem("this kind of computer isn't known here")
            : RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "mac-arm64" : "mac-x64";
        List<Download> downloads = JsonSerializer.Deserialize<List<Download>>(list, JsonSerializerOptions.Web) ?? [];
        IReadOnlyList<Download> mine = [.. downloads.Where(download => download.For == computer)];
        return mine.Count > 0 ? mine : throw new Problem($"tools/tools.json has nothing for this computer ({computer})");
    }

    /// <summary>Downloads a tool unless it is there in the right version. A file that isn't the one in the list is never unpacked.</summary>
    /// <param name="fetch">Gets the file at an address.</param>
    /// <param name="saysVersion">What a program answers when asked for its version, or null.</param>
    public static bool GetTool(Download download, string tools, bool check, TextWriter output, Func<string, byte[]> fetch, Func<string, string?> saysVersion)
    {
        string name = download.Tool + (OperatingSystem.IsWindows() ? ".exe" : "");
        string path = Path.Combine(tools, name);
        if (IsThere())
        {
            output.WriteLine($"{download.Tool} {download.Version} is there");
            return true;
        }
        if (check)
        {
            output.WriteLine($"{download.Tool} {download.Version} is missing");
            return false;
        }

        byte[] archive = fetch(download.Address);
        if (!Convert.ToHexStringLower(SHA256.HashData(archive)).Equals(download.Sha256, StringComparison.Ordinal))
            throw new Problem($"the download of {download.Tool} isn't the file tools.json describes, so it wasn't used: {download.Address}");
        byte[] program = Unpack(archive, download.Address, name);
        Directory.CreateDirectory(tools);
        File.WriteAllBytes(path, program);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, File.GetUnixFileMode(path) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
        if (!IsThere())
            throw new Problem($"{download.Tool} was downloaded, but doesn't run as version {download.Version}");
        output.WriteLine($"{download.Tool} {download.Version} was added");
        return true;

        bool IsThere() => File.Exists(path) && saysVersion(path)?.Contains(download.Version) == true;
    }

    /// <summary>The one file with this name in a .zip or .tar.gz, whatever folder it is in.</summary>
    private static byte[] Unpack(byte[] archive, string address, string name)
    {
        using MemoryStream packed = new(archive);
        using MemoryStream file = new();
        if (address.EndsWith(".zip"))
        {
            using ZipArchive zip = new(packed);
            if (zip.Entries.FirstOrDefault(entry => entry.Name == name) is { } entry)
            {
                using Stream content = entry.Open();
                content.CopyTo(file);
                return file.ToArray();
            }
        }
        else
        {
            using TarReader tar = new(new GZipStream(packed, CompressionMode.Decompress));
            while (tar.GetNextEntry() is { } entry)
            {
                if (entry.DataStream is not null && entry.Name.Split('/')[^1] == name)
                {
                    entry.DataStream.CopyTo(file);
                    return file.ToArray();
                }
            }
        }
        throw new Problem($"there is no {name} in {address}");
    }

    private static byte[] Fetch(string address)
    {
        using HttpClient client = new() { Timeout = TimeSpan.FromMinutes(5) };
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return client.GetByteArrayAsync(address).GetAwaiter().GetResult();
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
            {
                if (attempt == 4)
                    throw new Problem($"{address} couldn't be downloaded: {error.Message}");
                Thread.Sleep(TimeSpan.FromSeconds(attempt));
            }
        }
    }

    private static string? SaysVersion(string program)
    {
        try
        {
            return Programs.Ask(program, Path.GetDirectoryName(program)!, "--version").Output;
        }
        catch (Problem)
        {
            return null;
        }
    }

    /// <summary>vpk makes the installer. It has to be the version of the Velopack package.</summary>
    private static bool GetVpk(string root, bool check, TextWriter output)
    {
        string version = VelopackVersion().Match(File.ReadAllText(Path.Combine(root, "Directory.Packages.props"))).Groups["version"].Value;
        if (version.Length == 0)
            throw new Problem("Directory.Packages.props has no version for Velopack");
        string tools = Path.Combine(root, ".tools");
        bool there = Directory.Exists(Path.Combine(tools, ".store", "vpk", version));
        if (there || check)
            output.WriteLine($"vpk {version} is {(there ? "there" : "missing")}");
        else
            Programs.Show("dotnet", root, "tool", "update", "vpk", "--tool-path", tools, "--version", version, "--allow-downgrade");
        return there || !check;
    }

    private static bool TurnOnHook(string root, bool check, TextWriter output)
    {
        bool on = Programs.Ask("git", root, "config", "core.hooksPath").Output.Trim() == ".githooks";
        if (!on && !check)
            Programs.Need("git", root, "config", "core.hooksPath", ".githooks");
        output.WriteLine(on ? "the commit hook is on" : check ? "the commit hook is off" : "the commit hook was turned on");
        return on || !check;
    }

    [GeneratedRegex("Include=\"Velopack\" Version=\"(?<version>[^\"]+)\"")]
    private static partial Regex VelopackVersion();
}
