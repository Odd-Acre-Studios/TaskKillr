namespace TaskKillr.Core.Diagnostics;

/// <summary>TaskKillr's own lines. Command lines are never logged, since they can carry anything.</summary>
public sealed partial class DiagLog
{
    public void ReadFailed(Exception error) => Emit(DiagLevel.Warn, "Processes", "could not read the process list: " + error.Message);

    public void Kill(string report, bool succeeded, bool elevated) =>
        Emit(succeeded ? DiagLevel.Info : DiagLevel.Warn, "Kill", report + (elevated ? " (elevated)" : ""));

    public void RunnersFailed(string problem) => Emit(DiagLevel.Warn, "Runners", "could not read GitHub: " + problem);

    public void RunAction(string action, long run, bool succeeded) =>
        Emit(succeeded ? DiagLevel.Info : DiagLevel.Warn, "Runners", $"{action} run {run}: {(succeeded ? "asked" : "refused")}");
}
