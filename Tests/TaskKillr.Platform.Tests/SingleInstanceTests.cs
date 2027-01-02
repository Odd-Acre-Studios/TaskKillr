namespace TaskKillr.Platform.Tests;

public sealed class SingleInstanceTests
{
    private readonly string _name = "TaskKillr.Tests." + Guid.NewGuid().ToString("N");

    [Fact]
    public void TheSecondCopyIsTurnedAwayUntilTheFirstEnds()
    {
        using SingleInstance first = new(_name);
        first.TryBecomeFirst().Should().BeTrue();
        OnAnotherThread().Should().BeFalse();

        first.Dispose();
        OnAnotherThread().Should().BeTrue();
    }

    [Fact]
    public async Task TheSecondCopyMakesTheFirstShowItselfEachTime()
    {
        CancellationToken stop = TestContext.Current.CancellationToken;
        using CancellationTokenSource listening = CancellationTokenSource.CreateLinkedTokenSource(stop);
        using SemaphoreSlim shown = new(0);
        using SingleInstance first = new(_name);
        Task listener = first.ListenAsync(() => shown.Release(), listening.Token);

        for (int i = 0; i < 2; i++)
        {
            await Task.Run(() => new SingleInstance(_name).ShowFirst(), stop);
            (await shown.WaitAsync(TimeSpan.FromSeconds(10), stop)).Should().BeTrue();
        }
        await listening.CancelAsync();
        await listener;
    }

    /// <summary>A mutex lets its own thread in twice, so the second copy needs another one.</summary>
    private bool OnAnotherThread()
    {
        bool first = false;
        Thread thread = new(() =>
        {
            using SingleInstance second = new(_name);
            first = second.TryBecomeFirst();
        });
        thread.Start();
        thread.Join();
        return first;
    }
}
