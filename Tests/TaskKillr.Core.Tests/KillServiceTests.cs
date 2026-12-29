using TaskKillr.Core.Processes;

namespace TaskKillr.Core.Tests;

public sealed class KillServiceTests
{
    private const int Own = 9999;
    private readonly FakeMachine _machine = new();

    private KillReport Kill(ProcessRecord target, bool withChildren = true) => new KillService(_machine, _machine, Own).Kill(target, withChildren);

    [Fact]
    public void KillingTakesWhatItStartedButNotItself()
    {
        ProcessRecord target = _machine.Add(Make.Process(1, "UnrealEditor-Cmd.exe"));
        _machine.Add(Make.Process(2, "ShaderCompileWorker.exe", parent: 1, started: 1));
        _machine.Add(Make.Process(3, "conhost.exe", parent: 2, started: 2));
        _machine.Add(Make.Process(Own, "TaskKillr.exe", parent: 1, started: 1));
        _machine.Add(Make.Process(5, "ShaderCompileWorker.exe", parent: 40));

        KillReport report = Kill(target);
        report.Should().Be(new KillReport(true, "Killed UnrealEditor-Cmd.exe (1) and 2 it started.", 3, false));
        _machine.Ids.Should().BeEquivalentTo([Own, 5]);
        _machine.Prompts.Should().Be(0);
    }

    [Fact]
    public void OnlyThisOneLeavesTheRest()
    {
        ProcessRecord target = _machine.Add(Make.Process(1, "UnrealEditor-Cmd.exe"));
        _machine.Add(Make.Process(2, "ShaderCompileWorker.exe", parent: 1, started: 1));
        Kill(target, withChildren: false).Killed.Should().Be(1);
        _machine.Ids.Should().Equal(2);
    }

    [Fact]
    public void OpenEditorsAndProgramsWithALifeOfTheirOwnSurviveTheirStarter()
    {
        ProcessRecord hub = _machine.Add(Make.Process(1, "Unity Hub.exe"));
        _machine.Add(Make.Process(2, "Unity.exe", parent: 1, started: 1));
        _machine.Add(Make.Process(3, "rider64.exe", parent: 1, started: 1));
        _machine.Add(Make.Process(4, "Unity.Licensing.Client.exe", parent: 1, started: 1));
        Kill(hub);
        _machine.Ids.Should().BeEquivalentTo([2, 3]);
    }

    [Fact]
    public void AnUnrelatedProcessThatHasTheParentsOldIdIsNotAChild()
    {
        // 2 names 1 as its parent, but started before it: 1 is a reused id.
        ProcessRecord target = _machine.Add(Make.Process(1, "dotnet.exe", started: 60));
        _machine.Add(Make.Process(2, "important.exe", parent: 1, started: 5));
        Kill(target);
        _machine.Ids.Should().Equal(2);
    }

    [Fact]
    public void AReusedIdIsNeverKilled()
    {
        _machine.Add(Make.Process(1, "important.exe", started: 60));
        Kill(Make.Process(1, "ShaderCompileWorker.exe")).Text.Should().Be("ShaderCompileWorker.exe (1) had already ended.");
        _machine.Ids.Should().Equal(1);
    }

    [Fact]
    public void ItPromptsOnceAndOnlyForWhatWindowsRefused()
    {
        ProcessRecord target = _machine.Add(Make.Process(1, "UnrealEditor-Cmd.exe"));
        ProcessRecord admin = _machine.Add(Make.Process(2, "dotnet.exe", parent: 1, started: 1));
        _machine.NeedsAdmin.Add(admin.Key);

        Kill(target).Should().Be(new KillReport(true, "Killed UnrealEditor-Cmd.exe (1) and 1 it started.", 2, true));
        (_machine.Prompts, _machine.Elevated).Should().BeEquivalentTo((1, new[] { admin.Key }));
    }

    [Fact]
    public void TurningThePromptDownSaysSo()
    {
        ProcessRecord target = _machine.Add(Make.Process(1, "dotnet.exe"));
        _machine.NeedsAdmin.Add(target.Key);
        _machine.Approve = false;

        KillReport report = Kill(target);
        report.Succeeded.Should().BeFalse();
        report.Text.Should().Contain("turned down");
        _machine.Ids.Should().Equal(1);
    }

    [Fact]
    public void OneThatWillNotDieIsReported()
    {
        ProcessRecord target = _machine.Add(Make.Process(1, "UnrealEditor.exe"));
        _machine.Stuck.Add(target.Key);
        Kill(target).Should().Be(new KillReport(false, "Windows couldn't end UnrealEditor.exe (1). It may be waiting on a driver; a restart clears it.", 0, false));
    }

    private sealed class FakeMachine : IProcessSource, IProcessKiller
    {
        private readonly List<ProcessRecord> _running = [];
        public HashSet<ProcessKey> NeedsAdmin { get; } = [];
        public HashSet<ProcessKey> Stuck { get; } = [];
        public bool Approve { get; set; } = true;
        public int Prompts { get; private set; }
        public IReadOnlyList<ProcessKey> Elevated { get; private set; } = [];
        public IEnumerable<int> Ids => _running.Select(p => p.Id);

        public ProcessRecord Add(ProcessRecord process)
        {
            _running.Add(process);
            return process;
        }

        public IReadOnlyList<ProcessRecord> Read() => [.. _running];

        public IReadOnlyDictionary<ProcessKey, KillResult> Kill(IReadOnlyList<ProcessKey> processes) =>
            processes.ToDictionary(k => k, k => NeedsAdmin.Contains(k) ? KillResult.Denied : End(k));

        public bool KillElevated(IReadOnlyList<ProcessKey> processes)
        {
            Prompts++;
            Elevated = processes;
            if (Approve)
                processes.ToList().ForEach(k => End(k));
            return Approve;
        }

        public IReadOnlyList<ProcessKey> StillRunning(IReadOnlyList<ProcessKey> processes, TimeSpan wait) =>
            [.. processes.Where(k => _running.Any(p => p.Key == k))];

        private KillResult End(ProcessKey key)
        {
            if (!Stuck.Contains(key))
                _running.RemoveAll(p => p.Key == key);
            return KillResult.Killed;
        }
    }
}
