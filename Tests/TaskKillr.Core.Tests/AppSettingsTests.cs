using TaskKillr.Core.Settings;
using TaskKillr.Core.Windows;

namespace TaskKillr.Core.Tests;

/// <summary>What the app remembers, and that what 0.2.1 remembered still counts.</summary>
public sealed class AppSettingsTests
{
    private static readonly AppSettings From021 = new()
    {
        Window = new WindowPlacement(-1700, 100, 1420, 760, Maximized: true), OpenPage = "Unity", RefreshSeconds = 30, SortBy = SortColumn.Memory,
        SortDescending = false, ShowGames = false, ProjectFolders = [@"D:\Builds"], ExtraPrograms = ["node", "python"],
        ShowRunners = true, RunnersOpen = false, RunnersHeight = 320, RunnersWidth = 250,
    };

    private static SettingsKeeper<AppSettings> Open(ISettingsFile file) => new(file, TimeProvider.System);

    [Fact]
    public void AFileFrom021KeepsEverySetting()
    {
        MemorySettingsFile file = new(File.ReadAllText(RepositoryPaths.Resolve("Tests/Data/settings-0.2.1.json")));
        using SettingsKeeper<AppSettings> keeper = Open(file);

        keeper.Problem.Should().BeNull();
        keeper.Current.Should().BeEquivalentTo(From021);
    }

    [Fact]
    public void WhatIsSavedComesBackTheSame()
    {
        MemorySettingsFile file = new();
        using (SettingsKeeper<AppSettings> keeper = Open(file))
            keeper.Change(_ => From021 with { ShowRunners = false });

        Open(file).Current.Should().BeEquivalentTo(From021 with { ShowRunners = false });
    }

    [Fact]
    public void ValuesOutOfRangeBecomeTheirDefaults()
    {
        MemorySettingsFile file = new("""{"page":70,"refreshSeconds":0,"runnersHeight":-5,"runnersWidth":9,"projectFolders":null,"window":{"x":1,"y":2,"width":0,"height":700}}""");

        Open(file).Current.Should().BeEquivalentTo(AppSettings.Default);
    }
}
