using CommunityToolkit.Mvvm.ComponentModel;

namespace TaskKillr.App.ViewModels;

/// <summary>A page and its entry in the side rail.</summary>
public abstract partial class PageViewModel(string title, string glyph) : ObservableObject
{
    public string Title { get; } = title;

    /// <summary>The rail icon's path, on a 24 by 24 grid.</summary>
    public string Glyph { get; } = glyph;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText))]
    public partial int Count { get; protected set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOrphans), nameof(OrphanText))]
    public partial int Orphans { get; protected set; }

    public string CountText => Count == 0 ? "" : Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public bool HasOrphans => Orphans > 0;
    public string OrphanText => $"{Orphans} orphaned";
}
