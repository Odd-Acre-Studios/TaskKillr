using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace TaskKillr.App.ViewModels;

/// <summary>A page and its entry in the side rail.</summary>
public abstract partial class PageViewModel(string title, string icon, string tip) : ObservableObject
{
    public string Title { get; } = title;

    /// <summary>The rail icon's path, on a 24 by 24 canvas.</summary>
    public string Icon { get; } = icon;

    /// <summary>What the page is for, shown when its rail entry is pointed at.</summary>
    public string Tip { get; } = tip;

    /// <summary>A line under it in the rail, setting it apart from the pages below.</summary>
    public bool HasDivider { get; init; }

    /// <summary>Whether this is the page on screen.</summary>
    [ObservableProperty] public partial bool IsOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText))]
    public partial int Count { get; protected set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOrphans), nameof(OrphanText), nameof(OrphanTip))]
    public partial int Orphans { get; protected set; }

    public string CountText => Count == 0 ? "" : Count.ToString(CultureInfo.InvariantCulture);
    public bool HasOrphans => Orphans > 0;
    public string OrphanText => Orphans.ToString(CultureInfo.InvariantCulture);
    public string OrphanTip => $"{Orphans} orphaned: still running after what started {(Orphans == 1 ? "it" : "them")} ended.";
}
