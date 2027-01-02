using System.Diagnostics;
using TaskKillr.App.Screens;
using TaskKillr.Platform;

namespace TaskKillr.App.Tests;

/// <summary>The real program. The test holds the first copy's place, so the program hands over and ends before any window opens.</summary>
public sealed class ProgramTests
{
    [Fact]
    public async Task ScreenshotSavesEveryScreenWithoutAWindow()
    {
        string folder = Path.Combine(Path.GetTempPath(), "TaskKillr.Tests", Guid.NewGuid().ToString("N"));
        try
        {
            (await RunAsync("--screenshot", folder)).Should().Be(0);
            Directory.GetFiles(folder, "*.png").Should().HaveSameCount(ScreenState.All).And.OnlyContain(file => new FileInfo(file).Length > 5000);
            (await RunAsync("--screenshot")).Should().Be(1, "it needs a folder");
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    private static async Task<int> RunAsync(params string[] args)
    {
        using Process program = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "TaskKillr.exe"), args) { UseShellExecute = false })!;
        try
        {
            await program.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            return program.ExitCode;
        }
        finally
        {
            if (!program.HasExited)
                program.Kill();
        }
    }

    /// <summary>The uninstaller starts the program like this, and waits for it to end.</summary>
    [Fact]
    public void TheUninstallStepRunsAndEnds()
    {
        using Process program = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "TaskKillr.exe"), "--veloapp-uninstall 1.0.0") { UseShellExecute = false })!;
        try
        {
            program.WaitForExit(TimeSpan.FromSeconds(20)).Should().BeTrue();
            program.ExitCode.Should().Be(0);
        }
        finally
        {
            if (!program.HasExited)
                program.Kill();
        }
    }

    [Fact]
    public void ASecondCopyShowsTheFirstAndEnds()
    {
        using SingleInstance first = new("TaskKillr.Dev");
        Assert.SkipUnless(first.TryBecomeFirst(), "A dev copy is running");
        using CancellationTokenSource stop = new();
        using ManualResetEventSlim shown = new();
        _ = first.ListenAsync(shown.Set, stop.Token);

        using Process program = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "TaskKillr.exe")) { UseShellExecute = false })!;
        try
        {
            program.WaitForExit(TimeSpan.FromSeconds(20)).Should().BeTrue();
            program.ExitCode.Should().Be(0);
            shown.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).Should().BeTrue();
        }
        finally
        {
            if (!program.HasExited)
                program.Kill();
            stop.Cancel();
        }
    }
}
