using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using TaskKillr.App.Screens;

namespace TaskKillr.App.Tests;

/// <summary>Every screen in every state, from the same list the pictures are made of.</summary>
public sealed class ScreenTests
{
    public static TheoryData<string> States => [.. ScreenState.All.Select(state => state.Name)];

    [Theory]
    [MemberData(nameof(States))]
    public Task NothingIsCutOff(string name) => TestApp.Run(() =>
    {
        ScreenState state = ScreenState.All.Single(state => state.Name == name);
        using Stage stage = new(state.Setup);
        state.Arrange?.Invoke(stage);
        stage.Settle();

        stage.All<TextBlock>().Where(text => text.IsEffectivelyVisible && text.TextTrimming == TextTrimming.None && text.Bounds.Width > 0 && text.FindAncestorOfType<Views.FitPanel>() is null).Where(text => IsCut(text, stage.Window))
            .Select(text => text.Text).Should().BeEmpty();
    });

    [Fact]
    public void EachStateHasANameOfItsOwn() => ScreenState.All.Select(state => state.Name).Should().OnlyHaveUniqueItems();

    /// <summary>Less room than the text needs, or past the left or right edge of something that clips.</summary>
    private static bool IsCut(TextBlock text, Window window)
    {
        if (text.TextLayout.Width > text.Bounds.Width + 1)
            return true;
        return text.GetVisualAncestors().OfType<Control>().Where(around => around.ClipToBounds || around == window).Any(around =>
            text.TranslatePoint(default, around) is { } left && (left.X < -1 || left.X + text.Bounds.Width > around.Bounds.Width + 1));
    }
}
