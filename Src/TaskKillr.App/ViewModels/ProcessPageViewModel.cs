using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskKillr.App.Services;
using TaskKillr.Core.Diagnostics;
using TaskKillr.Core.Processes;
using TaskKillr.Core.Settings;

namespace TaskKillr.App.ViewModels;

/// <summary>One engine's processes.</summary>
public sealed partial class ProcessPageViewModel(AppHost host, Engine engine, string title, string icon, string tip,
    Func<ProcessRowViewModel, bool, Task> kill, Action sortChanged) : PageViewModel(title, icon, tip)
{
    private IReadOnlyList<TrackedProcess> _latest = [];
    private bool _wasRead;
    private bool _arranging;
    private string? _project;
    private CancellationTokenSource? _reading;

    public Engine Engine { get; } = engine;
    public ObservableCollection<ProcessRowViewModel> Rows { get; } = [];
    public bool IsEmpty => Rows.Count == 0;
    public string EmptyText => !_wasRead ? "Looking at what is running..." : _project is not null && _latest.Count > 0 ? "Nothing running for this project" : Engine == Engine.Global ? "No shared tools running" : $"Nothing from {Title} is running";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial ProcessRowViewModel? Selected { get; set; }

    public bool HasSelection => Selected is not null;

    /// <summary>All, then each project in the list. Empty while no process has a known project.</summary>
    public ObservableCollection<ProjectFilterViewModel> Filters { get; } = [];

    [ObservableProperty] public partial IReadOnlyList<string> Files { get; private set; } = [];
    [ObservableProperty] public partial string FilesText { get; private set; } = "";

    /// <summary>
    /// The pointer is over the list. Kills are one click with no question asked, so rows must not move under it: new
    /// ones go to the end and ended ones stay, dimmed, until the pointer leaves.
    /// </summary>
    public bool HoldOrder
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            if (!value)
                Arrange();
        }
    }

    public SortColumn SortBy => host.Settings.Current.SortBy;
    public bool SortDescending => host.Settings.Current.SortDescending;

    public void Show(IReadOnlyList<TrackedProcess> all)
    {
        _wasRead = true;
        _latest = [.. all.Where(t => t.Engine == Engine)];
        Count = _latest.Count;
        Orphans = _latest.Count(t => t.Orphaned);
        ShowFilters();
        Arrange();
    }

    /// <summary>Narrows the list to a project; the current one again shows everything.</summary>
    [RelayCommand]
    private void Filter(ProjectFilterViewModel filter)
    {
        _project = filter.IsCurrent ? null : filter.Project;
        ShowFilters();
        Arrange(force: true);
    }

    private static bool Matches(TrackedProcess tracked, string? project) =>
        project is null || project.Equals(tracked.Project ?? "", StringComparison.OrdinalIgnoreCase);

    // Pills are kept and updated rather than remade, so a refresh can't swallow a click on one.
    private void ShowFilters()
    {
        SortedSet<string> projects = new SortedSet<string>(_latest.Select(t => t.Project ?? ""), StringComparer.OrdinalIgnoreCase);
        // The chosen project keeps its pill after its last process ends: the list shouldn't widen by itself.
        if (_project is not null)
            projects.Add(_project);
        string?[] wanted = projects.All(p => p.Length == 0) ? [] : [null, .. projects.Where(p => p.Length > 0), .. projects.Where(p => p.Length == 0)];
        if (wanted.Length == 0)
            _project = null;

        for (int i = Filters.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(Filters[i].Project, StringComparer.OrdinalIgnoreCase))
                Filters.RemoveAt(i);
        }
        for (int i = 0; i < wanted.Length; i++)
        {
            if (i >= Filters.Count || !string.Equals(Filters[i].Project, wanted[i], StringComparison.OrdinalIgnoreCase))
                Filters.Insert(i, new ProjectFilterViewModel(wanted[i]));
            Filters[i].Count = _latest.Count(t => Matches(t, wanted[i]));
            Filters[i].IsCurrent = string.Equals(_project, wanted[i], StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Sorts by a column; the same one again turns it around.</summary>
    [RelayCommand]
    private void Sort(SortColumn column)
    {
        host.Settings.Change(s => s with
        {
            SortBy = column,
            SortDescending = s.SortBy == column ? !s.SortDescending : column is not (SortColumn.Name or SortColumn.Project or SortColumn.Id or SortColumn.Ports),
        });
        sortChanged();
    }

    /// <summary>Puts the rows in order now, whatever the pointer is doing (a header was just clicked).</summary>
    public void Resort()
    {
        OnPropertyChanged(nameof(SortBy));
        OnPropertyChanged(nameof(SortDescending));
        Arrange(force: true);
    }

    [RelayCommand]
    private Task KillAsync(ProcessRowViewModel? row) => row is { CanKill: true } ? kill(row, true) : Task.CompletedTask;

    [RelayCommand]
    private Task KillOnlyAsync(ProcessRowViewModel? row) => row is { CanKill: true } ? kill(row, false) : Task.CompletedTask;

    public void Reveal(ProcessRowViewModel row)
    {
        if (row.Path is { } path)
            host.Shell.File(path);
    }

    public string Describe(ProcessRowViewModel row) =>
        Format.ForAgent(row.Tracked, host.Time.GetUtcNow().UtcDateTime, LogRedactor.HideSecrets);

    private void Arrange(bool force = false)
    {
        DateTime now = host.Time.GetUtcNow().UtcDateTime;
        bool hold = HoldOrder && !force;
        ProcessRowViewModel? selected = Selected;
        _arranging = true;
        try
        {
            Dictionary<ProcessKey, TrackedProcess> latest = _latest.Where(t => Matches(t, _project)).ToDictionary(t => t.Key);
            for (int i = Rows.Count - 1; i >= 0; i--)
            {
                if (latest.Remove(Rows[i].Key, out TrackedProcess? tracked))
                    Rows[i].Update(tracked, now);
                else if (hold)
                    Rows[i].HasEnded = true;
                else
                    Rows.RemoveAt(i);
            }
            foreach (TrackedProcess added in Ordered(latest.Values))
                Rows.Add(new ProcessRowViewModel(added, now));

            if (!hold)
            {
                ProcessKey[] order = [.. Ordered(Rows.Select(r => r.Tracked)).Select(t => t.Key)];
                for (int i = 0; i < order.Length; i++)
                {
                    int from = i;
                    while (Rows[from].Key != order[i])
                        from++;
                    if (from != i)
                        Rows.Move(from, i);
                }
            }
        }
        finally
        {
            _arranging = false;
        }
        Selected = selected is not null && Rows.Contains(selected) ? selected : null;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
    }

    // Orphans always come first; the chosen column orders the rest, and the start time settles ties.
    private IEnumerable<TrackedProcess> Ordered(IEnumerable<TrackedProcess> rows)
    {
        Func<TrackedProcess, IComparable> by = SortBy switch
        {
            SortColumn.Name => t => t.Process.Name.ToUpperInvariant(),
            SortColumn.Project => t => t.Project?.ToUpperInvariant() ?? "\uFFFF", // unknown ones last
            SortColumn.Id => t => t.Process.Id,
            SortColumn.Cpu => t => t.CpuPercent,
            SortColumn.Memory => t => t.Process.Memory,
            SortColumn.GpuMemory => t => t.Process.GpuMemory,
            SortColumn.Handles => t => t.Process.Handles,
            SortColumn.Threads => t => t.Process.Threads,
            SortColumn.Ports => t => t.Process.Ports.Count == 0 ? int.MaxValue : int.Parse(t.Process.Ports[0].Split('/')[0], System.Globalization.CultureInfo.InvariantCulture),
            _ => t => -t.Key.Started, // longest up is earliest started
        };
        IOrderedEnumerable<TrackedProcess> orphansFirst = rows.OrderByDescending(t => t.Orphaned);
        return (SortDescending ? orphansFirst.ThenByDescending(by) : orphansFirst.ThenBy(by)).ThenBy(t => t.Key.Started).ThenBy(t => t.Key.Id);
    }

    partial void OnSelectedChanged(ProcessRowViewModel? oldValue, ProcessRowViewModel? newValue)
    {
        // Moving a row can make the list drop its selection for a moment; Arrange puts it back.
        if (!_arranging && oldValue != newValue)
            _ = ReadFilesAsync(newValue);
    }

    [RelayCommand]
    private Task RereadFilesAsync() => ReadFilesAsync(Selected);

    private async Task ReadFilesAsync(ProcessRowViewModel? row)
    {
        _reading?.Cancel();
        CancellationTokenSource reading = _reading = new CancellationTokenSource();
        Files = [];
        FilesText = row is null ? "" : "Looking up its files...";
        if (row is null)
            return;
        HeldFiles held;
        try
        {
            held = await Task.Run(() => host.Files.Read(row.Key, reading.Token), reading.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            held = new HeldFiles([], "Its files couldn't be read.");
        }
        if (reading.IsCancellationRequested)
            return;
        // Its project's own files are the interesting ones: anything outside the program's folder comes first.
        string? home = row.Path is { } path ? System.IO.Path.GetDirectoryName(path) + "\\" : null;
        Files = [.. held.Files.OrderBy(f => home is not null && f.StartsWith(home, StringComparison.OrdinalIgnoreCase))];
        FilesText = held.Note is { } note ? (Files.Count == 0 ? note : $"{Files.Count} files. {note}") : Files.Count == 1 ? "1 file" : $"{Files.Count} files";
    }
}
