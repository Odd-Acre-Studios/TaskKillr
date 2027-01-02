using TaskKillr.Core.Windows;

namespace TaskKillr.Core.Tests;

public sealed class PcWindowsTests
{
    private static readonly WindowPlacement Left = new(10, 20, 1000, 700);
    private static readonly WindowPlacement Right = new(2000, 20, 1000, 700, true);

    [Fact]
    public void EachPcHasItsOwnPlace()
    {
        IReadOnlyList<PcWindow> places = PcWindows.With(PcWindows.With(null, "DESK", Left), "LAPTOP", Right);
        places = PcWindows.With(places, "desk", Right);

        places.Should().HaveCount(2);
        PcWindows.On(places, "DESK").Should().Be(Right);
        PcWindows.On(places, "OTHER").Should().BeNull();
        PcWindows.On(null, "DESK").Should().BeNull();
    }

    [Fact]
    public void ThePcsNotUsedForLongestAreForgotten()
    {
        IReadOnlyList<PcWindow>? places = null;
        for (int i = 0; i < 30; i++)
            places = PcWindows.With(places, "PC" + i, Left);

        places.Should().HaveCount(PcWindows.Kept);
        PcWindows.On(places, "PC29").Should().Be(Left);
        PcWindows.On(places, "PC0").Should().BeNull();
    }

    [Fact]
    public void UnusableEntriesAreDropped() =>
        PcWindows.Checked([new("A", Left), null, new(null!, Left), new("B", null!), new("C", new(0, 0, 0, 0))]).Should().Equal(new PcWindow("A", Left));

    [Fact]
    public void AGoodListStaysTheSameSoNothingCountsAsChanged()
    {
        IReadOnlyList<PcWindow> places = PcWindows.With(null, "DESK", Left);

        PcWindows.Checked(places).Should().BeSameAs(places);
    }
}
