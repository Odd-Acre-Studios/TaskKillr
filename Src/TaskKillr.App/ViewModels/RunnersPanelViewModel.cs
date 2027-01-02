using System.Collections.ObjectModel;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskKillr.App.Services;
using TaskKillr.Core.Runners;

namespace TaskKillr.App.ViewModels;

/// <summary>The panel under every process list: GitHub's self-hosted runners and the runs that use them.</summary>
public sealed partial class RunnersPanelViewModel : ObservableObject
{
    public static readonly TimeSpan Pace = TimeSpan.FromSeconds(60);

    /// <summary>Coming back to the window reads again, but not more often than this.</summary>
    public static readonly TimeSpan Recent = TimeSpan.FromSeconds(30);

    /// <summary>How long GitHub gets to act before it is asked what happened.</summary>
    public static readonly TimeSpan AfterAsking = TimeSpan.FromSeconds(3);

    private readonly AppHost _host;
    private readonly RunnerWatch _watch;
    private readonly Action<string> _report;
    private readonly Action _closeDetails;
    private readonly SemaphoreSlim _oneAtATime = new(1);
    private RunnerReading? _latest;
    private DateTimeOffset _read = DateTimeOffset.MinValue;
    private GitHubProblem? _logged;
    private CancellationTokenSource _pause = new();
    private CancellationTokenSource? _signIn;

    /// <param name="report">Shows what went wrong with a click.</param>
    /// <param name="closeDetails">Closes the selected process's details, which take this panel's place.</param>
    public RunnersPanelViewModel(AppHost host, Action<string> report, Action closeDetails)
    {
        _host = host;
        _watch = new RunnerWatch(host.GitHub, host.Time);
        _report = report;
        _closeDetails = closeDetails;
    }

    public ObservableCollection<RunRowViewModel> Runs { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary), nameof(HasSummary))]
    public partial IReadOnlyList<RunnerRowViewModel> Runners { get; private set; } = [];

    /// <summary>A process's details are open. They and this panel don't both fit.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen), nameof(ShowLists), nameof(ShowNotice), nameof(HasSummary))]
    public partial bool MakeRoom { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowLists), nameof(ShowNotice), nameof(HasSummary), nameof(NoticeTitle), nameof(NoticeText), nameof(IsMissing), nameof(CanSignIn), nameof(SignInText))]
    public partial GitHubProblem? Problem { get; private set; }

    /// <summary>The code to type in the browser, while signing in.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoticeTitle), nameof(NoticeText), nameof(CanSignIn), nameof(IsMissing))]
    public partial string? Code { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoticeTitle), nameof(NoticeText), nameof(CanSignIn), nameof(IsMissing))]
    public partial bool IsSigningIn { get; private set; }

    /// <summary>Said beside the heading when the lists are out of date.</summary>
    [ObservableProperty] public partial string Stale { get; private set; } = "";

    public bool IsOpen => _host.Settings.Current.RunnersOpen && !MakeRoom;

    // Only these three take the lists' place; while GitHub can't be reached the last ones stay.
    private bool IsBlocked => Problem is GitHubProblem.NotInstalled or GitHubProblem.SignedOut or GitHubProblem.NeedsPermission;
    public bool ShowNotice => IsOpen && IsBlocked;
    public bool ShowLists => IsOpen && !IsBlocked;
    public bool HasSummary => !IsOpen && !IsBlocked && Runners.Count > 0;
    public string Summary => Runs.Count(r => r.IsWaiting && r.Run.IsActive) is > 0 and int waiting ? $"{waiting} waiting" : "";

    public string NoRunnersText => _latest is null ? Stale.Length > 0 ? "" : "Reading GitHub..." : Runners.Count == 0 ? "No self-hosted runners in the organizations you administer" : "";
    public string NoRunsText => _latest is null || Runs.Count > 0 ? "" : "Nothing in the last 6 hours";

    public bool IsMissing => Problem == GitHubProblem.NotInstalled && !IsSigningIn;
    public bool CanSignIn => Problem is GitHubProblem.SignedOut or GitHubProblem.NeedsPermission && !IsSigningIn;
    public string SignInText => Problem == GitHubProblem.NeedsPermission ? "Grant in browser" : "Sign in with browser";

    public string NoticeTitle => IsSigningIn
        ? Code is null ? "Asking GitHub for a code..." : "Enter this code in your browser"
        : Problem switch
        {
            GitHubProblem.NotInstalled => "GitHub CLI isn't installed",
            GitHubProblem.NeedsPermission => "GitHub needs one more permission",
            _ => "You're not signed in to GitHub",
        };

    public string NoticeText => IsSigningIn
        ? "It's already on your clipboard. This panel updates once you finish."
        : Problem switch
        {
            GitHubProblem.NotInstalled => "TaskKillr uses it to read your runners and runs.",
            GitHubProblem.NeedsPermission => "Listing an organization's runners needs admin:org.",
            _ => "Sign in with your browser to see your runners.",
        };

    /// <summary>The pointer is over the runs. Cancel and Re-run ask nothing first, so rows keep still, as in the process list.</summary>
    public bool HoldOrder
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            if (value)
                return;
            foreach (RunRowViewModel row in Runs)
                row.Release();
            Arrange();
        }
    }

    /// <summary>The size the lists were dragged to. What shows can be less, in a small window.</summary>
    public Size ListSize
    {
        get => new(_host.Settings.Current.RunnersWidth, _host.Settings.Current.RunnersHeight);
        set => _host.Settings.Change(s => s with { RunnersWidth = Math.Round(value.Width), RunnersHeight = Math.Round(value.Height) });
    }

    /// <summary>The heading: opens or closes the panel.</summary>
    [RelayCommand]
    private void Toggle()
    {
        bool open = !IsOpen;
        _host.Settings.Change(s => s with { RunnersOpen = open });
        HoldOrder = false;
        if (open && MakeRoom)
            _closeDetails();
        foreach (string changed in new[] { nameof(IsOpen), nameof(ShowLists), nameof(ShowNotice), nameof(HasSummary) })
            OnPropertyChanged(changed);
    }

    // Hiding the list isn't always a pointer exit.
    partial void OnMakeRoomChanged(bool value) => HoldOrder = false;

    [RelayCommand]
    public void ReadNow() => _pause.Cancel();

    public void ReadIfOld()
    {
        if (_host.Time.GetUtcNow() - _read >= Recent)
            ReadNow();
    }

    /// <summary>Reads GitHub every minute for as long as the app runs.</summary>
    /// <param name="wanted">Whether anyone can see the result.</param>
    public async Task RunAsync(Func<bool> wanted, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            using CancellationTokenSource pause = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _pause = pause;
            if (wanted() && _host.Settings.Current.ShowRunners)
                await ReadAsync(cancellationToken);
            await Task.Delay(Pace, _host.Time, pause.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            _pause = new CancellationTokenSource();
        }
    }

    public async Task ReadAsync(CancellationToken cancellationToken = default)
    {
        if (!await _oneAtATime.WaitAsync(0, CancellationToken.None))
            return;
        try
        {
            _read = _host.Time.GetUtcNow();
            _latest = await Task.Run(() => _watch.ReadAsync(cancellationToken), cancellationToken);
            Problem = null;
            Stale = "";
            _logged = null;
            Runners = [.. _latest.Runners.Select(r => new RunnerRowViewModel(r))];
            Arrange();
        }
        catch (GitHubException error)
        {
            Problem = error.Problem;
            Stale = IsBlocked ? "" : error.Message.Contains("limit", StringComparison.Ordinal) ? error.Message : "Couldn't reach GitHub";
            if (_logged != error.Problem)
                _host.Log.RunnersFailed(error.Problem.ToString());
            _logged = error.Problem;
        }
        catch (OperationCanceledException)
        {
            // the app is closing
        }
        finally
        {
            _oneAtATime.Release();
        }
        OnPropertyChanged(nameof(NoRunnersText));
        OnPropertyChanged(nameof(NoRunsText));
    }

    private void Arrange()
    {
        if (_latest is not { } latest)
            return;
        DateTimeOffset now = _host.Time.GetUtcNow();
        Dictionary<long, Run> left = latest.Runs.ToDictionary(r => r.Id);
        for (int i = Runs.Count - 1; i >= 0; i--)
        {
            if (left.Remove(Runs[i].Id, out Run? run))
                Runs[i].Update(run, latest.Runners, now, HoldOrder);
            else if (HoldOrder)
                Runs[i].Leave();
            else
                Runs.RemoveAt(i);
        }
        foreach (Run added in RunList.Order(left.Values))
            Runs.Add(new RunRowViewModel(added, latest.Runners, now));
        if (!HoldOrder)
        {
            for (int i = 0; i < latest.Runs.Count; i++)
            {
                int from = i;
                while (Runs[from].Id != latest.Runs[i].Id)
                    from++;
                if (from != i)
                    Runs.Move(from, i);
            }
        }
        OnPropertyChanged(nameof(Summary));
    }

    /// <summary>The row's button: whatever it says.</summary>
    [RelayCommand]
    private Task ActAsync(RunRowViewModel? row) => row?.Offered is { } action ? ActAsync(row, action) : Task.CompletedTask;

    [RelayCommand]
    private Task RerunAllAsync(RunRowViewModel? row) => row is { CanRerunAll: true } ? ActAsync(row, RunAction.RerunAll) : Task.CompletedTask;

    private async Task ActAsync(RunRowViewModel row, RunAction action)
    {
        row.Ask(action, _host.Time.GetUtcNow());
        string verb = action == RunAction.Cancel ? "cancel" : "re-run";
        try
        {
            await Task.Run(() => _host.GitHub.ActAsync(action, row.Run.Repository, row.Id, CancellationToken.None));
            _host.Log.RunAction(verb, row.Id, true);
        }
        catch (GitHubException error)
        {
            row.Refused();
            _host.Log.RunAction(verb, row.Id, false);
            _report($"Couldn't {verb} {row.Project} {row.Workflow}: {error.Message}");
            return;
        }
        await Task.Delay(AfterAsking, _host.Time);
        ReadNow();
    }

    [RelayCommand]
    private void OpenRun(RunRowViewModel? row)
    {
        if (row is not null)
            _host.GitHub.Open(row.Run.Url);
    }

    [RelayCommand]
    private void GetGh() => _host.GitHub.Open("https://cli.github.com/");

    [RelayCommand]
    private async Task SignInAsync()
    {
        if (IsSigningIn)
            return;
        using CancellationTokenSource signIn = _signIn = new CancellationTokenSource();
        bool addPermission = Problem == GitHubProblem.NeedsPermission;
        IsSigningIn = true;
        try
        {
            // Made here, so the code arrives on this thread.
            Progress<string> code = new Progress<string>(c =>
            {
                if (IsSigningIn)
                    Code = c;
            });
            await Task.Run(() => _host.GitHub.SignInAsync(addPermission, ((IProgress<string>)code).Report, signIn.Token));
            _watch.Reset();
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (GitHubException error)
        {
            _report("Couldn't sign in to GitHub: " + error.Message);
            return;
        }
        finally
        {
            _signIn = null;
            IsSigningIn = false;
            Code = null;
        }
        await ReadAsync();
    }

    [RelayCommand]
    public void CancelSignIn() => _signIn?.Cancel();
}
