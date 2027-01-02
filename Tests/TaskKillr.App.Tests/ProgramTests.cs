using System.Diagnostics;
using TaskKillr.Platform;

namespace TaskKillr.App.Tests;

/// <summary>The real program. The test holds the first copy's place, so the program hands over and ends before any window opens.</summary>
public sealed class ProgramTests
{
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
