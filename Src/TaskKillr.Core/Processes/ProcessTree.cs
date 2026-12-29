namespace TaskKillr.Core.Processes;

/// <summary>
/// Who started whom. Windows keeps a dead parent's id on its children and later hands that id to someone else, so a
/// parent counts only if it was there before its child.
/// </summary>
public sealed class ProcessTree
{
    private readonly Dictionary<int, ProcessRecord> _byId;
    private readonly ILookup<int, ProcessRecord> _byParent;

    public ProcessTree(IReadOnlyList<ProcessRecord> processes)
    {
        _byId = new Dictionary<int, ProcessRecord>(processes.Count);
        foreach (ProcessRecord process in processes)
            _byId[process.Id] = process;
        _byParent = processes.ToLookup(p => p.ParentId);
    }

    public ProcessRecord? Find(ProcessKey key) => _byId.TryGetValue(key.Id, out ProcessRecord? p) && p.Key == key ? p : null;

    public ProcessRecord? Parent(ProcessRecord process) => Earlier(process.ParentId, process);

    /// <summary>What a process depends on: the one it watches if it names one, else its parent. Null when that is gone.</summary>
    public ProcessRecord? Owner(ProcessRecord process) => Earlier(EngineRules.Watches(process) ?? process.ParentId, process);

    public IEnumerable<ProcessRecord> Children(ProcessRecord process) =>
        _byParent[process.Id].Where(c => c.Id != process.Id && c.Key.Started >= process.Key.Started);

    private ProcessRecord? Earlier(int id, ProcessRecord process) =>
        id != process.Id && _byId.TryGetValue(id, out ProcessRecord? found) && found.Key.Started <= process.Key.Started ? found : null;
}
