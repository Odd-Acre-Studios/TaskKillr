using TaskKillr.Core.Processes;

namespace TaskKillr.Core.Tests;

public sealed class EngineRulesTests
{
    [Theory]
    [InlineData("UnrealEditor.exe", "UnrealEditor.exe Game.uproject", Engine.Unreal, ProcessRole.Editor)]
    [InlineData("UnrealEditor.exe", "UnrealEditor.exe Game.uproject -game -ResX=1920", Engine.Unreal, ProcessRole.Game)]
    [InlineData("UnrealEditor.exe", "UnrealEditor.exe Game.uproject -game -RenderOffscreen -unattended", Engine.Unreal, ProcessRole.Headless)]
    [InlineData("UnrealEditor-Cmd.exe", "UnrealEditor-Cmd.exe Game.uproject -run=Cook", Engine.Unreal, ProcessRole.Headless)]
    [InlineData("ShaderCompileWorker.exe", null, Engine.Unreal, ProcessRole.Worker)]
    [InlineData("zenserver.exe", null, Engine.Unreal, ProcessRole.Service)]
    [InlineData("UnrealTraceServer.exe", "UnrealTraceServer.exe daemon", Engine.Unreal, ProcessRole.Service)]
    [InlineData("dotnet.exe", @"dotnet.exe ""..\DotNET\UnrealBuildTool\UnrealBuildTool.dll"" GameEditor", Engine.Unreal, ProcessRole.Worker)]
    [InlineData("Unity.exe", @"Unity.exe -projectPath C:\work\Game", Engine.Unity, ProcessRole.Editor)]
    [InlineData("Unity.exe", @"Unity.exe -batchmode -quit -projectPath C:\work\Game", Engine.Unity, ProcessRole.Headless)]
    [InlineData("Unity.exe", @"Unity.exe -adb2 -batchMode -name AssetImportWorker0", Engine.Unity, ProcessRole.Worker)]
    [InlineData("Unity Hub.exe", null, Engine.Unity, ProcessRole.Editor)]
    [InlineData("Unity.Licensing.Client.exe", null, Engine.Unity, ProcessRole.Service)]
    [InlineData("bee_backend.exe", null, Engine.Unity, ProcessRole.Worker)]
    [InlineData("Godot_v4.7.1-stable_mono_win64.exe", "godot.exe --path C:/work/Game --editor", Engine.Godot, ProcessRole.Editor)]
    [InlineData("Godot_v4.7.1-stable_mono_win64.exe", "godot.exe --headless --path C:/work/Game", Engine.Godot, ProcessRole.Headless)]
    [InlineData("Godot_v4.7.1-stable_mono_win64.exe", "godot.exe --path C:/work/Game --remote-debug tcp://127.0.0.1:6007", Engine.Godot, ProcessRole.Game)]
    public void AnEnginesOwnProgramsAreKnown(string name, string? line, Engine engine, ProcessRole role)
    {
        Identity? identity = EngineRules.Identify(Make.Process(1, name, line: line));
        (identity?.Engine, identity?.Role).Should().Be((engine, role));
    }

    [Theory]
    [InlineData("claude.exe", "claude.exe --add-dir E:/work/Game.uproject UnrealBuildTool")]
    [InlineData("pwsh.exe", @"pwsh.exe -c ""UnrealEditor.exe Game.uproject""")]
    [InlineData("zen.exe", null)]
    [InlineData("dotnet.exe", "dotnet.exe run")]
    public void MentioningAnEngineIsNotBeingPartOfIt(string name, string? line) =>
        EngineRules.Identify(Make.Process(1, name, line: line)).Should().BeNull();

    [Theory]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Some Game\UnityCrashHandler64.exe", true)]
    [InlineData(@"C:\Program Files\Epic Games\SomeGame\Engine\Binaries\Win64\CrashReportClient.exe", true)]
    [InlineData(@"C:\Program Files\Epic Games\UE_5.9\Engine\Binaries\Win64\CrashReportClient.exe", false)]
    public void AShippedGamesHelpersAreLeftOut(string path, bool leftOut) =>
        (EngineRules.Identify(Make.Process(1, Path.GetFileName(path), path: path)) is null).Should().Be(leftOut);

    [Fact]
    public void AGamesCrashHandlerIsNotTheEditors() =>
        EngineRules.Identify(Make.Process(1, "UnityCrashHandler64.exe", path: @"C:\Games\Some Game\UnityCrashHandler64.exe")).Should().BeNull();

    [Theory]
    [InlineData(@"UnrealEditor.exe ""E:\my work\Starfall\Starfall.uproject"" -game", @"E:\my work\Starfall\")]
    [InlineData("UnrealEditor.exe E:/work/Starfall/Starfall.uproject", "E:/work/Starfall/")]
    [InlineData("dotnet UnrealBuildTool.dll -Project=E:/work/Starfall/Starfall.uproject", "E:/work/Starfall/")]
    [InlineData(@"Unity.exe -projectPath ""C:\work\My Game""", @"C:\work\My Game")]
    [InlineData("UnrealEditor.exe Starfall.uproject", null)]
    [InlineData("godot.exe --path .", null)]
    public void TheProjectFolderIsReadFromTheCommandLine(string line, string? folder) => EngineRules.ProjectPath(line).Should().Be(folder);

    [Theory]
    [InlineData(@"UnrealEditor.exe ""E:\work\Starfall\Starfall.uproject"" -game", "Starfall")]
    [InlineData(@"Unity.exe -batchmode -projectPath ""C:\work\My Game\"" -quit", "My Game")]
    [InlineData("UnrealEditor.exe Starfall.uproject -game", "Starfall")]
    [InlineData(@"UnrealEditor.exe ""E:/work/My Game.uproject""", "My Game")]
    [InlineData("godot.exe --headless --path C:/work/Burrow", "Burrow")]
    [InlineData("dotnet.exe build", null)]
    [InlineData(null, null)]
    public void TheProjectIsReadFromTheCommandLine(string? line, string? project) => EngineRules.Project(line).Should().Be(project);
}
