namespace TaskKillr.Core.Diagnostics;

/// <summary>Where diagnostic lines go (the app's log file). Lines arrive already redacted.</summary>
public interface IDiagSink
{
    void Write(DiagLevel level, string scope, string message);
}

public enum DiagLevel
{
    Info,
    Warn,
    Error,
}

/// <summary>
/// Every line TaskKillr logs, as a typed method: the text lives here and nowhere else, and all of it passes through the
/// <see cref="LogRedactor"/>. Command lines are never logged, since they can carry anything.
/// </summary>
public sealed class DiagLog(IDiagSink sink, LogRedactor redactor)
{
    public LogRedactor Redactor => redactor;

    public void AppStarted(string version, bool devCopy) =>
        Emit(DiagLevel.Info, "App", "TaskKillr " + version + (devCopy ? " started (dev copy)" : " started"));

    public void AppStopped() => Emit(DiagLevel.Info, "App", "stopped");

    public void Crashed(string where, Exception error) => Emit(DiagLevel.Error, "Crash", where + ": " + error);

    public void SettingsSaveFailed() => Emit(DiagLevel.Warn, "Settings", "could not write settings.json");

    public void ReadFailed(Exception error) => Emit(DiagLevel.Warn, "Processes", "could not read the process list: " + error.Message);

    public void Kill(string report, bool succeeded, bool elevated) =>
        Emit(succeeded ? DiagLevel.Info : DiagLevel.Warn, "Kill", report + (elevated ? " (elevated)" : ""));

    public void RunnersFailed(string problem) => Emit(DiagLevel.Warn, "Runners", "could not read GitHub: " + problem);

    public void RunAction(string action, long run, bool succeeded) =>
        Emit(succeeded ? DiagLevel.Info : DiagLevel.Warn, "Runners", $"{action} run {run}: {(succeeded ? "asked" : "refused")}");

    public void UpdatesDisabled() => Emit(DiagLevel.Info, "Updates", "not an installed copy; updates are off");

    public void UpdateFound(string version) => Emit(DiagLevel.Info, "Updates", "found v" + version + "; downloading");

    public void UpdateDownloaded(string version) => Emit(DiagLevel.Info, "Updates", "v" + version + " downloaded; installs on quit");

    public void UpdateInstalling(string version) => Emit(DiagLevel.Info, "Updates", "restarting into v" + version);

    public void UpdateFailed(string error) => Emit(DiagLevel.Warn, "Updates", "check failed: " + error);

    private void Emit(DiagLevel level, string scope, string message) => sink.Write(level, scope, redactor.Redact(message));
}
