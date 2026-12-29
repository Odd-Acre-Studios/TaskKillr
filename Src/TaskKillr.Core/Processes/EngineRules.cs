using System.Text.RegularExpressions;

namespace TaskKillr.Core.Processes;

/// <summary>The page a process is listed on.</summary>
public enum Engine
{
    Unreal,
    Unity,
    Godot,

    /// <summary>.NET's own tools and apps under development, when no game engine started them.</summary>
    DotNet,

    /// <summary>Any other development tool that can't be tied to one engine.</summary>
    Global,
}

public enum ProcessRole
{
    /// <summary>A window someone is working in. Nothing else's kill takes it down, and it is never an orphan.</summary>
    Editor,

    /// <summary>An editor running without a window: a commandlet, a batch build, a server.</summary>
    Headless,

    /// <summary>A running game.</summary>
    Game,

    /// <summary>A helper that should end with whatever started it.</summary>
    Worker,

    /// <summary>Meant to outlive what started it (a build server, a cache): having no parent is normal.</summary>
    Service,
}

/// <summary>What a process is, from its own name, path and command line.</summary>
public sealed record Identity(Engine Engine, ProcessRole Role, string What);

/// <summary>Recognizes the engines' own programs and the tools they share.</summary>
public static partial class EngineRules
{
    /// <summary>Tools more than one engine uses; an engine claims one through its parent or its command line.</summary>
    public static readonly IReadOnlyList<string> SharedTools =
    [
        "dotnet", "MSBuild", "VBCSCompiler", "csc", "testhost", "vstest.console", "cl", "link", "lld-link", "clang", "clang++", "clang-cl", "rc", "mspdbsrv", "vctip",
        "cmake", "ninja", "java", "javaw", "adb", "gradle",
    ];

    private static readonly HashSet<string> DotNetTools = new(StringComparer.OrdinalIgnoreCase)
    {
        "dotnet", "MSBuild", "VBCSCompiler", "csc", "testhost", "vstest.console",
    };

    // Every Avalonia build leaves one behind on purpose; it ends by itself.
    private const string BuildTelemetry = "Avalonia.BuildServices.Collector";

    // Programs with a life of their own. An editor may have opened one, but it isn't part of the editor: it gets no
    // page from its parent, and killing the editor leaves it running.
    private static readonly HashSet<string> StandAlone = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "devenv", "rider64", "Code", "Cursor", "claude", "chrome", "msedge", "firefox", "brave", "WindowsTerminal",
        "blender", "Photoshop", "notepad", "Notepad++", "EpicGamesLauncher", "steam",
    };

    // Windows' own plumbing under almost every console program; it ends by itself.
    private static readonly HashSet<string> Plumbing = new(StringComparer.OrdinalIgnoreCase) { "conhost", "OpenConsole" };

    public static string BaseName(string name) => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    public static bool StandsAlone(string name) => StandAlone.Contains(BaseName(name));

    /// <summary>Any copy of TaskKillr: killing it from itself, or from another copy, helps nobody.</summary>
    public static bool IsThisApp(string name) => BaseName(name).Equals("TaskKillr", StringComparison.OrdinalIgnoreCase);

    /// <summary>Runs one job for a self-hosted GitHub Actions runner, and ends with it.</summary>
    public static bool IsJobWorker(string name) => BaseName(name).Equals("Runner.Worker", StringComparison.OrdinalIgnoreCase);

    public static bool IsPlumbing(string name) => Plumbing.Contains(BaseName(name));

    public static bool IsSharedTool(string name, IReadOnlyList<string> extra) =>
        SharedTools.Contains(BaseName(name), StringComparer.OrdinalIgnoreCase)
        || extra.Any(e => BaseName(e.Trim()).Equals(BaseName(name), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Installed from a store. Shipped games carry their engine's helpers (crash handlers, web helpers), and those are
    /// a game being played, not one being made. Epic's own engine folders (UE_5.x) are the exception.
    /// </summary>
    public static bool IsStoreInstall(string? path)
    {
        if (path is null)
            return false;
        string p = path.Replace('/', '\\');
        return Has(p, @"\steamapps\") || Has(p, @"\XboxGames\") || Has(p, @"\GOG Galaxy\Games\") || Has(p, @"\GOG Games\")
            || (Has(p, @"\Epic Games\") && !Has(p, @"\Epic Games\UE_"));
    }

    /// <summary>The engine a process says it belongs to, or null when it doesn't.</summary>
    public static Identity? Identify(ProcessRecord process)
    {
        if (IsStoreInstall(process.Path))
            return null;
        string name = BaseName(process.Name);
        string path = (process.Path ?? "").Replace('/', '\\');
        string line = process.CommandLine ?? "";

        if (UnrealName().IsMatch(name))
            return Unreal(name, line);
        // Every Unity game ships a crash handler; outside the editor it belongs wherever its game does.
        if (name.StartsWith("UnityCrashHandler", StringComparison.OrdinalIgnoreCase) && !Has(path, @"\Editor\"))
            return null;
        if (UnityName().IsMatch(name))
            return Unity(name, line);
        if (name.StartsWith("godot", StringComparison.OrdinalIgnoreCase))
            return Godot(line);

        bool shared = IsSharedTool(name, []);
        if (Has(path, @"\Engine\Binaries\") || Has(path, @"\Engine\Build\") || Has(path, @"\Engine\Extras\"))
            return new Identity(Engine.Unreal, ToolRole(name, line), "Engine tool");
        if (Has(path, @"\Editor\Data\"))
            return new Identity(Engine.Unity, ToolRole(name, line), "Editor tool");
        // Only shared tools are judged by their command line: anything else (an agent, a shell) may merely mention an engine.
        if (shared && UnrealLine().IsMatch(line))
            return new Identity(Engine.Unreal, ToolRole(name, line), Has(line, "AutomationTool") ? "Automation tool" : "Build tool");
        if (shared && UnityLine().IsMatch(line))
            return new Identity(Engine.Unity, ToolRole(name, line), "Build tool");
        if (shared && GodotLine().IsMatch(line))
            return new Identity(Engine.Godot, ToolRole(name, line), "Build tool");
        return null;
    }

    /// <summary>What a tool without an engine is.</summary>
    public static Identity Shared(ProcessRecord process)
    {
        ProcessRole role = ToolRole(BaseName(process.Name), process.CommandLine ?? "");
        string name = BaseName(process.Name);
        string what = Has(process.CommandLine ?? "", BuildTelemetry) ? "Avalonia build telemetry" : role == ProcessRole.Service ? "Build server"
            : name.Equals("dotnet", StringComparison.OrdinalIgnoreCase) ? DotNetCommand(process.CommandLine)
            : name.Equals("WerFault", StringComparison.OrdinalIgnoreCase) ? "Crash report" : "Tool";
        return new Identity(DotNetTools.Contains(name) ? Engine.DotNet : Engine.Global, role, what);
    }

    // Many rows can be dotnet.exe: "dotnet test" or the program it hosts tells them apart.
    private static string DotNetCommand(string? line)
    {
        string argument = FirstArgument().Match(line ?? "") is { Success: true } match ? match.Groups["arg"].Value : "";
        if (argument.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            return argument[(argument.LastIndexOfAny(['/', '\\']) + 1)..];
        return argument.Length > 0 && argument.All(char.IsAsciiLetter) ? "dotnet " + argument.ToLowerInvariant() : "Tool";
    }

    /// <summary>
    /// The process one was started to serve, when its command line names it. Unreal's crash reporter is started through a
    /// go-between that exits at once, so its parent is always gone; what it watches is what matters.
    /// </summary>
    public static int? Watches(ProcessRecord process) =>
        // Windows' crash reporter names the crashed process with a plain -p, which means other things elsewhere.
        (BaseName(process.Name).Equals("WerFault", StringComparison.OrdinalIgnoreCase) ? CrashedId() : WatchedId()).Match(process.CommandLine ?? "") is { Success: true } match && int.TryParse(match.Groups["id"].ValueSpan, out int id) ? id : null;

    /// <summary>The project folder on a command line, when it gives the whole path.</summary>
    public static string? ProjectPath(string? commandLine)
    {
        if (string.IsNullOrEmpty(commandLine))
            return null;
        string? path = UnrealPath().Match(commandLine) is { Success: true } unreal ? unreal.Groups["path"].Value
            : ProjectFolder().Match(commandLine) is { Success: true } folder ? (folder.Groups["quoted"].Success ? folder.Groups["quoted"] : folder.Groups["bare"]).Value
            : null;
        return path is [_, ':', '/' or '\\', ..] ? path : null;
    }

    /// <summary>The project named on a command line ("Starfall" for ...\Starfall.uproject), or null.</summary>
    public static string? Project(string? commandLine)
    {
        if (string.IsNullOrEmpty(commandLine))
            return null;
        if (UnrealProject().Match(commandLine) is { Success: true } unreal)
            return unreal.Groups["name"].Value;
        if (ProjectFolder().Match(commandLine) is { Success: true } folder)
        {
            string path = (folder.Groups["quoted"].Success ? folder.Groups["quoted"] : folder.Groups["bare"]).Value.TrimEnd('/', '\\');
            string name = path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
            return name.Length is 0 || name == "." ? null : name;
        }
        return null;
    }

    private static Identity Unreal(string name, string line)
    {
        if (name.StartsWith("UnrealEditor", StringComparison.OrdinalIgnoreCase) || name.StartsWith("UE4Editor", StringComparison.OrdinalIgnoreCase))
        {
            if (name.EndsWith("-Cmd", StringComparison.OrdinalIgnoreCase) || UnrealUnattended().IsMatch(line))
                return new Identity(Engine.Unreal, ProcessRole.Headless, HasFlag(line, "server") ? "Server" : HasFlag(line, "game") ? "Unattended game" : "Commandlet");
            return HasFlag(line, "game")
                ? new Identity(Engine.Unreal, ProcessRole.Game, "Game from the editor")
                : new Identity(Engine.Unreal, ProcessRole.Editor, "Editor");
        }
        return name.ToUpperInvariant() switch
        {
            "ZENSERVER" => new(Engine.Unreal, ProcessRole.Service, "Asset cache server"),
            "UNREALTRACESERVER" => new(Engine.Unreal, ProcessRole.Service, "Trace server"),
            "SWITCHBOARDLISTENER" => new(Engine.Unreal, ProcessRole.Service, "Switchboard listener"),
            "SHADERCOMPILEWORKER" => new(Engine.Unreal, ProcessRole.Worker, "Shader compiler"),
            "LIVECODINGCONSOLE" => new(Engine.Unreal, ProcessRole.Worker, "Live Coding"),
            "UNREALINSIGHTS" or "LIVELINKHUB" or "UNREALFRONTEND" => new(Engine.Unreal, ProcessRole.Editor, "Engine app"),
            string n when n.StartsWith("CRASHREPORTCLIENT", StringComparison.Ordinal) => new(Engine.Unreal, ProcessRole.Worker, "Crash reporter"),
            _ => new(Engine.Unreal, ProcessRole.Worker, "Engine tool"),
        };
    }

    private static Identity Unity(string name, string line)
    {
        if (name.Equals("Unity", StringComparison.OrdinalIgnoreCase))
        {
            if (Has(line, "AssetImportWorker"))
                return new Identity(Engine.Unity, ProcessRole.Worker, "Asset import worker");
            return HasFlag(line, "batchmode")
                ? new Identity(Engine.Unity, ProcessRole.Headless, "Batch mode")
                : new Identity(Engine.Unity, ProcessRole.Editor, "Editor");
        }
        return name.ToUpperInvariant() switch
        {
            "UNITY HUB" => new(Engine.Unity, ProcessRole.Editor, "Hub"),
            "UNITY.LICENSING.CLIENT" => new(Engine.Unity, ProcessRole.Service, "Licensing"),
            "UNITYSHADERCOMPILER" => new(Engine.Unity, ProcessRole.Worker, "Shader compiler"),
            "UNITYPACKAGEMANAGER" => new(Engine.Unity, ProcessRole.Worker, "Package manager"),
            "UNITYCRASHHANDLER64" or "UNITYCRASHHANDLER32" => new(Engine.Unity, ProcessRole.Worker, "Crash handler"),
            "BEE_BACKEND" => new(Engine.Unity, ProcessRole.Worker, "Script build"),
            _ => new(Engine.Unity, ProcessRole.Worker, "Editor tool"),
        };
    }

    private static Identity Godot(string line)
    {
        if (HasFlag(line, "headless"))
            return new Identity(Engine.Godot, ProcessRole.Headless, "Headless");
        if (HasFlag(line, "e") || HasFlag(line, "editor") || HasFlag(line, "project-manager"))
            return new Identity(Engine.Godot, ProcessRole.Editor, "Editor");
        return HasFlag(line, "path") || HasFlag(line, "remote-debug") || HasFlag(line, "scene")
            ? new Identity(Engine.Godot, ProcessRole.Game, "Game from the editor")
            : new Identity(Engine.Godot, ProcessRole.Editor, "Editor");
    }

    // Build servers stay up on purpose, for the next build.
    private static ProcessRole ToolRole(string name, string line) =>
        name.Equals("VBCSCompiler", StringComparison.OrdinalIgnoreCase) || name.Equals("mspdbsrv", StringComparison.OrdinalIgnoreCase)
        || Has(line, "VBCSCompiler") || Has(line, BuildTelemetry) || Has(line, "GradleDaemon") || Has(line, "nodeReuse:true") || Has(line, "/nodemode:")
        || (name.Equals("adb", StringComparison.OrdinalIgnoreCase) && Has(line, "fork-server"))
            ? ProcessRole.Service
            : ProcessRole.Worker;

    private static bool Has(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);

    // -flag, --flag or /flag as a whole word.
    private static bool HasFlag(string line, string flag) =>
        Regex.IsMatch(line, @"(?<=^|[\s""])(--?|/)" + Regex.Escape(flag) + @"(?=$|[\s""=])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [GeneratedRegex(@"^(Unreal\w+(-.+)?|UE4Editor(-.+)?|ShaderCompileWorker(-.+)?|CrashReportClient(Editor)?(-.+)?|zenserver|LiveCodingConsole|LiveLinkHub|InterchangeWorker(-.+)?|Uba(Agent|Cli|Host|Detours|CacheService)|SwitchboardListener)$", RegexOptions.IgnoreCase)]
    private static partial Regex UnrealName();

    [GeneratedRegex(@"^(Unity|Unity Hub|Unity\..+|UnityShaderCompiler|UnityPackageManager|UnityCrashHandler(32|64)|UnityLinker|UnityAutoQuitter|bee_backend|il2cpp(-compile)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex UnityName();

    [GeneratedRegex(@"UnrealBuildTool|AutomationTool|UnrealBuildAccelerator|\.uproject\b|[\\/]Engine[\\/](Build|Binaries|Source)[\\/]", RegexOptions.IgnoreCase)]
    private static partial Regex UnrealLine();

    [GeneratedRegex(@"[\\/]Editor[\\/]Data[\\/]|[\\/]Library[\\/](Bee|PackageCache)[\\/]|-projectPath\b", RegexOptions.IgnoreCase)]
    private static partial Regex UnityLine();

    [GeneratedRegex(@"[\\/]\.godot[\\/]|GodotTools|GodotSharp", RegexOptions.IgnoreCase)]
    private static partial Regex GodotLine();

    [GeneratedRegex(@"(?<=^|\s)-(unattended|nullrhi|RenderOffscreen|server|run=)", RegexOptions.IgnoreCase)]
    private static partial Regex UnrealUnattended();

    [GeneratedRegex(@"(?<=\s)(-MONITOR=|--attach\s+)(?<id>\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex WatchedId();

    // Only a quoted path can have spaces in it.
    [GeneratedRegex(@"""(?:[^""]*[\\/])?(?<name>[^\\/""=:]+)\.uproject""|(?<name>[^\\/""=:\s]+)\.uproject\b", RegexOptions.IgnoreCase)]
    private static partial Regex UnrealProject();

    [GeneratedRegex(@"(?<=\s)-p\s+(?<id>\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex CrashedId();

    // After the program itself, quoted or not.
    [GeneratedRegex(@"^\s*(?:""[^""]*""|\S+)\s+(?:exec\s+)?(?:""(?<arg>[^""]+)""|(?<arg>\S+))", RegexOptions.IgnoreCase)]
    private static partial Regex FirstArgument();

    // The folder a full .uproject path is in.
    [GeneratedRegex(@"""(?<path>[a-z]:[\\/][^""]*?)[^""\\/]+\.uproject""|(?<![^\s=])(?<path>[a-z]:[\\/][^""\s]*?)[^""\s\\/]+\.uproject\b", RegexOptions.IgnoreCase)]
    private static partial Regex UnrealPath();

    [GeneratedRegex(@"(?<=\s)(-projectPath|--path)[\s=]+(""(?<quoted>[^""]+)""|(?<bare>[^\s""]+))", RegexOptions.IgnoreCase)]
    private static partial Regex ProjectFolder();
}
