using Avalonia;
using Avalonia.Data.Converters;
using TaskKillr.Core.Settings;
using TaskKillr.Core.Updates;

namespace TaskKillr.App.ViewModels;

/// <summary>Small questions the views ask.</summary>
public static class Is
{
    public static readonly IValueConverter Info = new FuncValueConverter<UpdateBannerTone?, bool>(t => t == UpdateBannerTone.Info);
    public static readonly IValueConverter Ready = new FuncValueConverter<UpdateBannerTone?, bool>(t => t == UpdateBannerTone.Ready);
    public static readonly IValueConverter Warn = new FuncValueConverter<UpdateBannerTone?, bool>(t => t == UpdateBannerTone.Warn);

    /// <summary>Whether the list is sorted by the column named in the parameter.</summary>
    public static readonly IValueConverter Column = new FuncValueConverter<SortColumn, SortColumn, bool>((now, column) => now == column);

    public static readonly IValueConverter Seconds = new FuncValueConverter<int, string>(s => $"Every {s} seconds");

    /// <summary>A rail item's margin, with room for the line under it if it has one.</summary>
    public static readonly IValueConverter AboveDivider = new FuncValueConverter<bool, Thickness>(divider => new Thickness(0, 0, 0, divider ? 21 : 4));

    /// <summary>The sort arrow: down for largest first.</summary>
    public static readonly IValueConverter Arrow = new FuncValueConverter<bool, string>(descending => descending ? "M1 1 L4 5 L7 1" : "M1 5 L4 1 L7 5");
}
