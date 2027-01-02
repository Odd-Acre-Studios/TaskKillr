namespace TaskKillr.Core.Processes;

/// <summary>A process on one of the pages.</summary>
/// <param name="Orphaned">What it depended on has ended, and it isn't something meant to go on alone.</param>
/// <param name="StartedBy">Who started it, as far as that's known: "UnrealEditor.exe (4242)".</param>
public sealed record TrackedProcess(ProcessRecord Process, Identity Identity, bool Orphaned, string StartedBy, string? Project, double CpuPercent)
{
    public ProcessKey Key => Process.Key;
    public Engine Engine => Identity.Engine;
}

public sealed record TrackerOptions(bool ShowGames, IReadOnlyList<string> ProjectFolders, IReadOnlyList<string> ExtraPrograms)
{
    public static readonly TrackerOptions Default = new(true, [], []);
}

/// <summary>
/// Sorts each reading of the machine's processes onto the engines' pages. It remembers what it learned while a parent
/// was alive, so a worker still says whose it was after that parent has gone.
/// </summary>
public sealed class ProcessTracker(IGameFinder games, IProjectFinder projects, int processors, int ownId)
{
    private sealed record Memory(Identity Identity, string? Parent, string? Project);

    private Dictionary<ProcessKey, Memory> _known = [];
    private Dictionary<ProcessKey, TimeSpan> _cpu = [];
    private long? _readAt;

    /// <param name="timestamp">When the reading was taken, in <see cref="TimeSpan"/> ticks of any steady clock.</param>
    public IReadOnlyList<TrackedProcess> Track(IReadOnlyList<ProcessRecord> processes, TrackerOptions options, long timestamp)
    {
        ProcessTree tree = new ProcessTree(processes);
        Dictionary<ProcessKey, Identity?> resolved = new Dictionary<ProcessKey, Identity?>();
        Dictionary<ProcessKey, Memory> known = new Dictionary<ProcessKey, Memory>();
        List<TrackedProcess> result = new List<TrackedProcess>();
        double elapsed = _readAt is { } before ? timestamp - before : 0;

        foreach (ProcessRecord process in processes)
        {
            if (process.Id == ownId || EngineRules.IsThisApp(process.Name) || EngineRules.IsPlumbing(process.Name) || Resolve(process, 0) is not { } identity)
                continue;
            if (identity.Role == ProcessRole.Game && !options.ShowGames)
                continue;

            _known.TryGetValue(process.Key, out Memory? memory);
            ProcessRecord? parent = tree.Parent(process);
            string? parentName = parent?.Name ?? memory?.Parent;
            string? project = NamedProject(process) ?? memory?.Project;
            ProcessRecord? job = Lineage(process).FirstOrDefault(p => EngineRules.IsJobWorker(p.Name));
            project ??= (job is null ? null : projects.JobProject(job)) ?? StartProject(process);
            known[process.Key] = new Memory(identity, parentName, project);

            string startedBy = parentName is null
                ? $"a program that has ended ({process.ParentId})"
                : parent is null ? $"{parentName} ({process.ParentId}), which has ended" : $"{parentName} ({process.ParentId})";
            if (job is not null)
                startedBy += ", in a GitHub Actions job";
            bool orphaned = identity.Role is ProcessRole.Worker or ProcessRole.Headless && tree.Owner(process) is null;
            double cpu = elapsed > 0 && _cpu.TryGetValue(process.Key, out TimeSpan last)
                ? Math.Clamp((process.CpuTime - last).Ticks / elapsed / processors * 100, 0, 100)
                : 0;
            result.Add(new TrackedProcess(process, identity, orphaned, startedBy, project, cpu));
        }

        _known = known;
        _cpu = processes.ToDictionary(p => p.Key, p => p.CpuTime);
        _readAt = timestamp;
        return result;

        Identity? Resolve(ProcessRecord process, int depth)
        {
            if (resolved.TryGetValue(process.Key, out Identity? done))
                return done;
            Identity? identity = depth > 32 || EngineRules.StandsAlone(process.Name) ? null : Decide(process, depth);
            return resolved[process.Key] = identity;
        }

        Identity? Decide(ProcessRecord process, int depth)
        {
            if (EngineRules.Identify(process) is { } own)
                return own;
            if (EngineRules.IsStoreInstall(process.Path))
                return null;
            Engine? found = process.Path is { } path ? games.EngineOf(path, options.ProjectFolders) : null;
            if (found is { } engine and not Engine.DotNet)
                return new Identity(engine, ProcessRole.Game, "Game");
            // Started by something on an engine's page: it goes on that page too.
            Identity? from = tree.Owner(process) is { } owner ? Resolve(owner, depth + 1) : null;
            if (from is { Engine: not (Engine.Global or Engine.DotNet) })
                return Helper(process, from.Engine);
            if (_known.TryGetValue(process.Key, out Memory? memory) && memory.Identity.Engine != Engine.Global)
                return memory.Identity;
            // An app nobody is waiting for any more is as stuck as any tool, so it can be an orphan.
            if (found is Engine.DotNet)
                return new Identity(Engine.DotNet, ProcessRole.Worker, "App");
            if (from is { Engine: Engine.DotNet } && EngineRules.Shared(process).Engine != Engine.DotNet)
                return Helper(process, Engine.DotNet);
            return EngineRules.IsSharedTool(process.Name, options.ExtraPrograms) ? EngineRules.Shared(process) : null;
        }

        static Identity Helper(ProcessRecord process, Engine engine)
        {
            Identity asTool = EngineRules.Shared(process);
            return asTool with { Engine = engine, What = asTool.What == "Tool" ? "Helper" : asTool.What };
        }

        // The project a command line opens: its own, or that of whatever started it.
        string? NamedProject(ProcessRecord process) => Lineage(process)
            .Select(p => (EngineRules.ProjectPath(p.CommandLine) is { } path ? projects.ProjectAt(path) : null) ?? EngineRules.Project(p.CommandLine))
            .FirstOrDefault(name => name is not null);

        // The project it was launched from. This outlives the parent, so it still names an orphan's.
        string? StartProject(ProcessRecord process) => Lineage(process)
            .SelectMany(p => projects.StartFolders(p.Key)).Select(projects.ProjectAt).FirstOrDefault(name => name is not null);

        IEnumerable<ProcessRecord> Lineage(ProcessRecord process)
        {
            ProcessRecord? at = process;
            for (int depth = 0; at is not null && depth < 32 && !EngineRules.StandsAlone(at.Name); depth++, at = tree.Owner(at))
                yield return at;
        }
    }
}
