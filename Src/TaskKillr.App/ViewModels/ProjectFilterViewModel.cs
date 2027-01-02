using CommunityToolkit.Mvvm.ComponentModel;

namespace TaskKillr.App.ViewModels;

/// <summary>A pill above a list that narrows it to one project.</summary>
/// <param name="project">The project; "" for processes whose project isn't known, null for everything.</param>
public sealed partial class ProjectFilterViewModel(string? project) : ObservableObject
{
    public string? Project { get; } = project;

    public string Label => Project switch
    {
        null => "All",
        "" => "No project",
        _ => Project,
    };

    public string Tip => Project is null ? "Shows every project." : $"Shows only {(Project.Length == 0 ? "what has no known project" : Project)}. Click it again for everything.";

    [ObservableProperty] public partial int Count { get; set; }
    [ObservableProperty] public partial bool IsCurrent { get; set; }
}
