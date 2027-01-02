using TaskKillr.Core;
using TaskKillr.Core.Diagnostics;
using TaskKillr.Core.Settings;
using TaskKillr.Core.Updates;

namespace TaskKillr.App.Screens;

// Stand-ins for the world outside the app. The pictures and the tests use them to bring it into any state without touching anything real.

/// <summary>A settings file in memory that can be locked or refuse to be written.</summary>
internal sealed class PretendSettingsFile(string? text) : ISettingsFile
{
    public string? Text { get; private set; } = text;
    public bool IsLocked { get; init; }
    public Exception? WriteFailure { get; set; }

    public string? Read() => Text;

    public void Write(string text)
    {
        if (WriteFailure is not null)
            throw WriteFailure;
        Text = text;
    }

    public string? SetAside() => IsLocked ? null : "settings.json.unreadable-20270101T120000Z";
}

/// <summary>Writes down what it was asked to open, and opens nothing.</summary>
internal sealed class PretendShell : IShellOpen
{
    public List<string> Opened { get; } = [];

    /// <summary>When set, opening a folder fails with this.</summary>
    public Exception? Failure { get; set; }

    public void Folder(string folder)
    {
        if (Failure is not null)
            throw Failure;
        Opened.Add(folder);
    }

    public void File(string file) => Opened.Add(file);

    public void GitHub(string address) => Opened.Add(address);
}

/// <summary>An update feed that says what it is told to.</summary>
internal sealed class PretendUpdater : IUpdater
{
    public bool IsInstalled { get; set; }
    public string? Offered { get; set; }

    /// <summary>When set, the check waits for this, or fails with it.</summary>
    public TaskCompletionSource<string?>? Check { get; set; }

    /// <summary>When set, a download waits for this.</summary>
    public TaskCompletionSource? Download { get; set; }

    public List<bool> Installs { get; } = [];

    public Task<string?> CheckAsync(CancellationToken cancellationToken) => Check?.Task ?? Task.FromResult(Offered);

    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken)
    {
        progress(42);
        return Download?.Task ?? Task.CompletedTask;
    }

    public void InstallAfterExit(bool restart) => Installs.Add(restart);
}

internal sealed class PretendAutoStart : IAutoStart
{
    public bool IsOn { get; private set; }
    public bool IsBlockedByWindows { get; set; }
    public Exception? Failure { get; set; }

    public void Turn(bool on)
    {
        if (Failure is not null)
            throw Failure;
        IsOn = on;
    }
}

internal sealed class PretendLog : IDiagSink
{
    public List<string> Lines { get; } = [];

    public void Write(DiagLevel level, string scope, string message) => Lines.Add($"{scope}: {message}");
}

/// <summary>Always the same moment, so the same picture comes out every time.</summary>
internal sealed class StoppedClock : TimeProvider
{
    public static readonly DateTimeOffset Moment = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => Moment;
}
