namespace TaskKillr.Core.Diagnostics;

public enum DiagLevel
{
    Info,
    Warn,
    Error,
}

/// <summary>Where log lines go: the log file, or memory in tests. Secrets are already removed.</summary>
public interface IDiagSink
{
    void Write(DiagLevel level, string scope, string message);
}

/// <summary>
/// Everything the app writes to its log, each line as its own method, so no line can skip the redactor. An app adds its own
/// lines in a second file of this class.
/// </summary>
public sealed partial class DiagLog(IDiagSink sink)
{
    public void AppStarted(string version, string copy) => Emit(DiagLevel.Info, "App", $"version {version} started ({copy})");

    public void AppStopped() => Emit(DiagLevel.Info, "App", "stopped");

    public void SettingsUnreadable(string reason, string? keptAs) => Emit(DiagLevel.Warn, "Settings",
        $"the file can't be used, started with the defaults; {(keptAs is null ? "it couldn't be renamed, so nothing is saved this time" : "kept as " + keptAs)}; {reason}");

    public void SettingsNotSaved(Exception error) => Emit(DiagLevel.Warn, "Settings", "not saved: " + error.Message);

    public void UpdatesOff() => Emit(DiagLevel.Info, "Updates", "not an installed copy, so updates are off");

    public void UpdateFound(string version) => Emit(DiagLevel.Info, "Updates", $"found {version}, downloading");

    public void UpdateReady(string version) => Emit(DiagLevel.Info, "Updates", $"{version} is downloaded and installs on quit");

    public void UpdateInstalling(string version) => Emit(DiagLevel.Info, "Updates", $"restarting into {version}");

    public void UpdateSkipped(string version) => Emit(DiagLevel.Info, "Updates", $"{version} is skipped");

    public void UpdateFailed(Exception error) => Emit(DiagLevel.Warn, "Updates", "failed: " + error.Message);

    public void StartWithWindowsFailed(Exception error) => Emit(DiagLevel.Warn, "App", "Start with Windows couldn't be changed: " + error.Message);

    public void CommandNotAdded(Exception error) => Emit(DiagLevel.Warn, "App", "the command couldn't be added to PATH: " + error.Message);

    public void FolderNotOpened(Exception error) => Emit(DiagLevel.Warn, "App", "a folder couldn't be opened: " + error.Message);

    /// <summary>An error nothing caught, whole, with the errors inside it and where they happened.</summary>
    public void Crashed(string where, Exception error) => Emit(DiagLevel.Error, "Crash", $"{where}: {error}");

    private void Emit(DiagLevel level, string scope, string message) => sink.Write(level, scope, LogRedactor.Redact(message));
}

/// <summary>A log that is not kept, for the demo.</summary>
public sealed class NoDiagSink : IDiagSink
{
    public void Write(DiagLevel level, string scope, string message)
    {
    }
}
