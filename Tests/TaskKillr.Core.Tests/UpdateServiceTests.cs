using Microsoft.Extensions.Time.Testing;
using TaskKillr.Core.Diagnostics;
using TaskKillr.Core.Updates;

namespace TaskKillr.Core.Tests;

public sealed class UpdateServiceTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly ScriptedUpdater _updater = new();

    private UpdateService Create() => new(_updater, _time, new DiagLog(new NoDiagSink()));

    [Fact]
    public void ItChecksAfterFiveSecondsAndThenEveryHour()
    {
        using UpdateService service = Create();
        service.Start();
        _time.Advance(TimeSpan.FromSeconds(4));
        _updater.Checks.Should().Be(0);
        _time.Advance(TimeSpan.FromSeconds(1));
        _updater.Checks.Should().Be(1);
        _time.Advance(TimeSpan.FromHours(2));
        _updater.Checks.Should().Be(3);
        service.State.Status.Should().Be(UpdateStatus.UpToDate);
    }

    [Fact]
    public async Task ACopyThatIsNotInstalledNeverChecks()
    {
        _updater.IsInstalled = false;
        using UpdateService service = Create();
        service.Start();
        _time.Advance(TimeSpan.FromDays(1));
        await service.CheckAsync();

        _updater.Checks.Should().Be(0);
        service.State.Status.Should().Be(UpdateStatus.Off);
    }

    [Fact]
    public async Task WhatItFindsIsDownloadedAndInstallsOnQuit()
    {
        _updater.Offered = "2.0.0";
        using UpdateService service = Create();
        List<UpdateStatus> seen = [];
        service.Changed += state => seen.Add(state.Status);
        await service.CheckAsync();
        service.State.Should().Be(new UpdateState(UpdateStatus.Ready, "2.0.0"));
        seen.Should().Equal(UpdateStatus.Checking, UpdateStatus.Downloading, UpdateStatus.Downloading, UpdateStatus.Ready);

        _updater.Installs.Should().BeEmpty();
        service.OnQuit();
        _updater.Installs.Should().Equal(false);
    }

    [Fact]
    public async Task RestartAndInstallAsksForANormalCloseFirst()
    {
        _updater.Offered = "2.0.0";
        using UpdateService service = Create();
        int quits = 0;
        service.QuitRequested += () => quits++;
        service.RestartAndInstall();
        quits.Should().Be(0);

        await service.CheckAsync();
        service.RestartAndInstall();
        quits.Should().Be(1);
        _updater.Installs.Should().BeEmpty("the app still has to save");
        service.OnQuit();
        _updater.Installs.Should().Equal(true);
    }

    [Fact]
    public async Task AFailedCheckIsNotTheEnd()
    {
        _updater.Failure = new HttpRequestException("offline");
        using UpdateService service = Create();
        await service.CheckAsync();
        service.State.Status.Should().Be(UpdateStatus.Failed);

        _updater.Failure = null;
        await service.CheckAsync();
        service.State.Status.Should().Be(UpdateStatus.UpToDate);
    }

    private sealed class ScriptedUpdater : IUpdater
    {
        public bool IsInstalled { get; set; } = true;
        public string? Offered { get; set; }
        public Exception? Failure { get; set; }
        public int Checks { get; private set; }
        public List<bool> Installs { get; } = [];

        public Task<string?> CheckAsync(CancellationToken cancellationToken)
        {
            Checks++;
            return Failure is null ? Task.FromResult(Offered) : Task.FromException<string?>(Failure);
        }

        public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken)
        {
            progress(60);
            return Task.CompletedTask;
        }

        public void InstallAfterExit(bool restart) => Installs.Add(restart);
    }
}
