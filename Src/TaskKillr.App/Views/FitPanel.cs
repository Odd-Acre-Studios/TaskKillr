using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace TaskKillr.App.Views;

/// <summary>
/// Names side by side: all of them if there is room, else as many as fit and a "+2" that says which are left out when
/// pointed at. As plain text, or as pills.
/// </summary>
public sealed class FitPanel : Panel
{
    public static readonly StyledProperty<IReadOnlyList<string>> ItemsProperty = AvaloniaProperty.Register<FitPanel, IReadOnlyList<string>>(nameof(Items), []);
    public static readonly StyledProperty<bool> PillsProperty = AvaloniaProperty.Register<FitPanel, bool>(nameof(Pills));

    private const double Gap = 5;

    static FitPanel() => AffectsMeasure<FitPanel>(ItemsProperty, PillsProperty);

    public FitPanel()
    {
        ClipToBounds = true;
        Background = Brushes.Transparent; // so the whole of it can be pointed at, not only the letters
    }

    public IReadOnlyList<string> Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public bool Pills
    {
        get => GetValue(PillsProperty);
        set => SetValue(PillsProperty, value);
    }

    /// <summary>How many names are showing.</summary>
    public int Shown { get; private set; }

    /// <summary>The "+2" showing now, if any.</summary>
    public Control? More => Shown < Items.Count ? Children[Items.Count + Shown - 1] : null;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PillsProperty || change.Property == ItemsProperty && !change.GetOldValue<IReadOnlyList<string>>().SequenceEqual(Items))
            Fill();
    }

    // The names, then a "+n" for each number that could be left out, so measuring never has to change a child.
    private void Fill()
    {
        Children.Clear();
        for (int i = 0; i < Items.Count; i++)
            Children.Add(Piece(Items[i] + (Pills || i == Items.Count - 1 ? "" : ","), null));
        for (int shown = 1; shown < Items.Count; shown++)
            Children.Add(Piece($"+{Items.Count - shown}", string.Join(", ", Items.Skip(shown))));
    }

    private Border Piece(string text, string? tip)
    {
        var piece = new Border
        {
            Background = Brushes.Transparent,
            Child = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center },
        };
        if (Pills)
        {
            piece.Classes.AddRange(["pill", "quiet"]);
            piece.ClearValue(Border.BackgroundProperty);
            piece.Margin = default;
        }
        if (tip is not null)
        {
            piece.Classes.Add("more");
            ToolTip.SetTip(piece, tip);
            ToolTip.SetShowDelay(piece, 100);
        }
        return piece;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (Control child in Children)
            child.Measure(Size.Infinity);
        int count = Items.Count;
        Shown = count;
        while (Shown > 1 && Width(Shown) > availableSize.Width)
            Shown--;
        // Even one name can be too long: it is cut short, leaving room for the "+n".
        if (count > 0 && Width(Shown) > availableSize.Width)
            Children[0].Measure(new Size(Math.Max(0, availableSize.Width - (More is { } more ? Gap + more.DesiredSize.Width : 0)), double.PositiveInfinity));
        return new Size(count == 0 ? 0 : Math.Min(Width(Shown), availableSize.Width), Children.Select(c => c.DesiredSize.Height).DefaultIfEmpty().Max());

        double Width(int shown) => Children.Take(shown).Sum(c => c.DesiredSize.Width) + Gap * (shown - 1)
            + (shown < count ? Gap + Children[count + shown - 1].DesiredSize.Width : 0);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;
        Control? more = More;
        for (int i = 0; i < Children.Count; i++)
        {
            Control child = Children[i];
            bool showing = i < Shown || child == more;
            // The rest wait outside, where they are neither seen nor pointed at.
            child.Arrange(showing ? new Rect(x, 0, child.DesiredSize.Width, finalSize.Height) : new Rect(-10_000, 0, child.DesiredSize.Width, finalSize.Height));
            if (showing)
                x += child.DesiredSize.Width + Gap;
        }
        return finalSize;
    }
}
