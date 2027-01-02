using Microsoft.Extensions.Time.Testing;
using TaskKillr.Core.Diagnostics;
using TaskKillr.Core.Settings;

namespace TaskKillr.Platform.Tests;

/// <summary>The settings file and the log, on a real disk, in a folder of their own.</summary>
public sealed class FileTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "TaskKillr.Tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));

    private string SettingsPath => Path.Combine(_folder, "settings.json");

    [Fact]
    public void SettingsComeBackAndNothingElseIsLeftInTheFolder()
    {
        SettingsFile file = new(SettingsPath, _time);
        file.Read().Should().BeNull();
        file.Write("one");
        file.Write("two");

        file.Read().Should().Be("two");
        Directory.GetFiles(_folder).Should().Equal(SettingsPath);
    }

    [Fact]
    public void AnUnreadableFileIsKeptUnderANewNameWithTheTime()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsPath, "{ broken");
        using SettingsKeeper<AppSettings> keeper = new(new SettingsFile(SettingsPath, _time), _time);

        keeper.Problem!.KeptAs.Should().Be("settings.json.unreadable-20270101T120000Z");
        File.ReadAllText(Path.Combine(_folder, keeper.Problem.KeptAs!)).Should().Be("{ broken");
    }

    [Fact]
    public void ALockedFileIsNeitherReplacedNorLost()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsPath, "{ \"showGames\": false }");
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        using (SettingsKeeper<AppSettings> keeper = new(new SettingsFile(SettingsPath, _time), _time))
        {
            keeper.Problem.Should().NotBeNull();
            keeper.Problem!.KeptAs.Should().BeNull();
            keeper.Change(settings => settings with { SortBy = SortColumn.Name });
        }

        File.ReadAllText(SettingsPath).Should().Be("{ \"showGames\": false }");
    }

    [Fact]
    public void OnlyTheNewestFiveUnreadableCopiesAreKept()
    {
        SettingsFile file = new(SettingsPath, _time);
        for (int i = 0; i < 8; i++)
        {
            file.Write("broken " + i);
            file.SetAside();
            _time.Advance(TimeSpan.FromMinutes(1));
        }

        string[] copies = Directory.GetFiles(_folder);
        copies.Should().HaveCount(SettingsFile.CopiesKept);
        copies.Select(File.ReadAllText).Should().Contain("broken 7").And.NotContain("broken 2");
    }

    [Fact]
    public void TheLogRollsOverAndNeverBecomesMoreThanTwoFiles()
    {
        string path = Path.Combine(_folder, "logs", "app.log");
        using LogFile log = new(path, _time, maxBytes: 200);
        for (int i = 0; i < 50; i++)
            log.Write(DiagLevel.Info, "Test", "line " + i);

        Directory.GetFiles(Path.GetDirectoryName(path)!).Should().BeEquivalentTo([path, log.OlderPath]);
        new FileInfo(log.OlderPath).Length.Should().BeLessThan(300);
        log.Dispose();
        File.ReadAllText(path).Should().Contain("2027-01-01 12:00:00.000Z [INFO] Test: line 49");
    }

    [Fact]
    public void ALogThatCannotBeWrittenStopsNothing()
    {
        Directory.CreateDirectory(_folder);
        string blocked = Path.Combine(_folder, "blocked");
        File.WriteAllText(blocked, "a file where the folder should be");
        using LogFile log = new(Path.Combine(blocked, "app.log"), _time);

        FluentActions.Invoking(() => log.Write(DiagLevel.Error, "Test", "line")).Should().NotThrow();
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }
}
