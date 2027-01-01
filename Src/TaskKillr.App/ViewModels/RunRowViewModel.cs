using CommunityToolkit.Mvvm.ComponentModel;
using TaskKillr.Core.Runners;

namespace TaskKillr.App.ViewModels;

/// <summary>A runner and the tags that fit beside each other.</summary>
public sealed class RunnerRowViewModel(Runner runner)
{
    /// <summary>Roughly what a row has room for, in letters; each pill's padding counts as three.</summary>
    private const int Room = 36;

    public string Name { get; } = runner.Name;
    public string Status { get; } = !runner.Online ? "Offline" : runner.Busy ? "Busy" : "Idle";
    public bool IsBusy { get; } = runner is { Online: true, Busy: true };
    public bool IsIdle { get; } = runner is { Online: true, Busy: false };
    public bool IsOffline { get; } = !runner.Online;
    public IReadOnlyList<string> Tags { get; } = Fit(RunList.Telling(runner.Tags));
    public string AllTags { get; } = string.Join(", ", runner.Tags);

    private static IReadOnlyList<string> Fit(IReadOnlyList<string> tags)
    {
        int used = 0;
        int shown = tags.TakeWhile(t => (used += t.Length + 3) <= Room).Count();
        return shown == tags.Count ? tags : [.. tags.Take(shown), $"+{tags.Count - shown}"];
    }
}

/// <summary>One run in the panel.</summary>
public sealed partial class RunRowViewModel : ObservableObject
{
    private RunAction? _offered;

    public RunRowViewModel(Run run, IReadOnlyList<Runner> runners, DateTimeOffset now)
    {
        Run = run;
        Update(run, runners, now, hold: false);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(IsWaiting), nameof(IsRunning), nameof(HasFailed), nameof(HasPassed), nameof(CanRerunAll))]
    public partial Run Run { get; private set; }

    public long Id => Run.Id;
    public string Project => Run.Project;
    public string Workflow => Run.Workflow;
    public string About => $"{Run.Title}\n{Run.Branch}";

    public string Status => Run.State == RunState.NeedsApproval ? "Needs OK" : Run.State.ToString();
    public bool IsWaiting => Run.State is RunState.Waiting or RunState.NeedsApproval;
    public bool IsRunning => Run.State == RunState.Running;
    public bool HasFailed => Run.State == RunState.Failed;
    public bool HasPassed => Run.State == RunState.Passed;
    public bool CanRerunAll => !Run.IsActive;

    [ObservableProperty] public partial string StatusTip { get; private set; } = "";
    [ObservableProperty] public partial string Runner { get; private set; } = "";
    [ObservableProperty] public partial string AllRunners { get; private set; } = "";
    [ObservableProperty] public partial string Time { get; private set; } = "";

    /// <summary>What its button says; empty for a passed run, which has none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasButton))]
    public partial string ButtonText { get; private set; } = "";

    public bool HasButton => ButtonText.Length > 0;

    /// <summary>False while asked for, and while the pointer is over a button that would now do something else.</summary>
    [ObservableProperty] public partial bool CanAct { get; private set; }

    /// <summary>No longer listed, and kept only because the pointer is over the list.</summary>
    [ObservableProperty] public partial bool HasLeft { get; private set; }

    /// <summary>Asked of GitHub, which hasn't shown it yet.</summary>
    private (RunAction Action, RunState State, int Attempt, DateTimeOffset At)? _asked;

    public RunAction? Offered => CanAct ? _offered : null;

    public void Update(Run run, IReadOnlyList<Runner> runners, DateTimeOffset now, bool hold)
    {
        Run = run;
        HasLeft = false;
        StatusTip = run.WaitingFor(runners) ?? (run.IsActive ? $"Started {run.Started.ToLocalTime():t}" : $"Finished {run.Updated.ToLocalTime():t}");
        Runner = run.Runners.Count switch { 0 => "–", 1 => run.Runners[0], int n => $"{run.Runners[0]} +{n - 1}" };
        AllRunners = run.Runners.Count == 0 ? "No runner yet" : string.Join(", ", run.Runners);
        Time = Short(run.Length(now));
        // GitHub can take a while to act, or never do it: the button comes back after two minutes.
        if (_asked is { } asked && (run.Attempt != asked.Attempt || run.State != asked.State && !(asked.Action == RunAction.Cancel && run.IsActive) || now - asked.At > TimeSpan.FromMinutes(2)))
            _asked = null;
        ShowButton(hold);
    }

    public void Ask(RunAction action, DateTimeOffset now)
    {
        _asked = (action, Run.State, Run.Attempt, now);
        ShowButton(hold: false);
    }

    /// <summary>GitHub said no.</summary>
    public void Refused()
    {
        _asked = null;
        ShowButton(hold: false);
    }

    /// <summary>The pointer left, so the button may mean something new.</summary>
    public void Release() => ShowButton(hold: false);

    public void Leave() => (HasLeft, CanAct) = (true, false);

    private void ShowButton(bool hold)
    {
        RunAction? next = Run.State switch
        {
            RunState.Waiting or RunState.Running => RunAction.Cancel,
            RunState.Failed => RunAction.RerunFailed,
            RunState.Cancelled => RunAction.RerunAll,
            _ => null, // a passed run may be a release: repeating it is in the right-click menu only
        };
        bool changedUnderPointer = hold && (next != _offered || !CanAct && _asked is null);
        _offered = next;
        ButtonText = _asked is { } asked ? asked.Action == RunAction.Cancel ? "Cancelling" : "Starting" : next switch { null => "", RunAction.Cancel => "Cancel", _ => "Re-run" };
        CanAct = next is not null && _asked is null && !changedUnderPointer && !HasLeft;
    }

    private static string Short(TimeSpan time) => time switch
    {
        { TotalMinutes: < 1 } => $"{time.Seconds}s",
        { TotalHours: < 1 } => $"{time.Minutes}m",
        { TotalDays: < 1 } => $"{time.Hours}h {time.Minutes}m",
        _ => $"{(int)time.TotalDays}d {time.Hours}h",
    };
}
