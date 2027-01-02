namespace TaskKillr.Core.Processes;

public enum KillResult
{
    Killed,

    /// <summary>It had already ended.</summary>
    Gone,

    /// <summary>Windows wants an administrator for this one.</summary>
    Denied,

    /// <summary>The kill was accepted, but the process is still there (a driver can hold one up).</summary>
    StillRunning,
}

/// <summary>Ends processes. Implementations check the start time, so a reused id is never killed.</summary>
public interface IProcessKiller
{
    /// <summary>Kills with the app's own rights; never prompts.</summary>
    IReadOnlyDictionary<ProcessKey, KillResult> Kill(IReadOnlyList<ProcessKey> processes);

    /// <summary>Asks Windows for an administrator's approval and kills; false if that was turned down.</summary>
    bool KillElevated(IReadOnlyList<ProcessKey> processes);

    IReadOnlyList<ProcessKey> StillRunning(IReadOnlyList<ProcessKey> processes, TimeSpan wait);
}

/// <param name="Text">What to tell the user.</param>
public sealed record KillReport(bool Succeeded, string Text, int Killed, bool Elevated);

public static class KillPlan
{
    /// <summary>
    /// The process and everything it started, itself first so it can't start replacements. Editors and programs with a
    /// life of their own below it are left running, as is this app.
    /// </summary>
    public static IReadOnlyList<ProcessRecord> WithChildren(ProcessRecord target, ProcessTree tree, int ownId)
    {
        List<ProcessRecord> plan = new List<ProcessRecord>();
        HashSet<int> seen = new HashSet<int> { ownId };
        Queue<ProcessRecord> next = new Queue<ProcessRecord>([target]);
        while (next.TryDequeue(out ProcessRecord? process))
        {
            if (!seen.Add(process.Id))
                continue;
            plan.Add(process);
            foreach (ProcessRecord child in tree.Children(process))
            {
                if (!EngineRules.StandsAlone(child.Name) && EngineRules.Identify(child)?.Role != ProcessRole.Editor)
                    next.Enqueue(child);
            }
        }
        return plan;
    }
}

/// <summary>Kills a process, asking for elevation only when Windows refuses without it.</summary>
public sealed class KillService(IProcessSource source, IProcessKiller killer, int ownId)
{
    public static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(3);

    public KillReport Kill(ProcessRecord target, bool withChildren)
    {
        // Read again: the list on screen can be seconds old.
        ProcessTree tree = new ProcessTree(source.Read());
        if (tree.Find(target.Key) is not { } current)
            return new KillReport(true, $"{target.Name} ({target.Id}) had already ended.", 0, false);

        IReadOnlyList<ProcessRecord> plan = withChildren ? KillPlan.WithChildren(current, tree, ownId) : [current];
        ProcessKey[] keys = [.. plan.Select(p => p.Key)];
        IReadOnlyDictionary<ProcessKey, KillResult> results = killer.Kill(keys);
        ProcessKey[] denied = [.. keys.Where(k => results.GetValueOrDefault(k) == KillResult.Denied)];

        bool elevated = false;
        bool declined = false;
        if (denied.Length > 0)
        {
            elevated = killer.KillElevated(denied);
            declined = !elevated;
        }

        IReadOnlyList<ProcessKey> left = killer.StillRunning(keys, declined ? TimeSpan.Zero : ExitWait);
        int killed = keys.Count(k => !left.Contains(k) && results.GetValueOrDefault(k) != KillResult.Gone);
        string name = $"{target.Name} ({target.Id})";
        if (left.Count == 0)
        {
            int others = Math.Max(0, killed - 1);
            return new KillReport(true, others == 0 ? $"Killed {name}." : $"Killed {name} and {others} it started.", killed, elevated);
        }

        string names = string.Join(", ", left.Take(3).Select(k => plan.First(p => p.Key == k)).Select(p => $"{p.Name} ({p.Id})"))
            + (left.Count > 3 ? $" and {left.Count - 3} more" : "");
        return new KillReport(false, declined
            ? $"Not killed: {names} needs an administrator's approval, and the prompt was turned down."
            : $"Windows couldn't end {names}. It may be waiting on a driver; a restart clears it.", killed, elevated);
    }
}
