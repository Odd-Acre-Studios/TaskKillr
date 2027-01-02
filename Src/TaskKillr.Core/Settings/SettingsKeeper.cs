using System.Text.Json;
using System.Text.Json.Serialization;

namespace TaskKillr.Core.Settings;

/// <summary>Where the settings text is kept. The app uses a file, the demo and the tests use memory.</summary>
public interface ISettingsFile
{
    /// <summary>The saved text, or null when nothing was ever saved. Throws when it is there but can't be read.</summary>
    string? Read();

    /// <summary>Replaces the saved text whole. Throws when it can't.</summary>
    void Write(string text);

    /// <summary>Renames a file that can't be used, and returns its new name; null when that failed too.</summary>
    string? SetAside();
}

/// <summary>What an app's settings record must offer.</summary>
public interface ISettings<T>
{
    /// <summary>The version of the file's layout, so a later app can tell old files apart.</summary>
    int Version { get; }

    static abstract int CurrentVersion { get; }

    /// <summary>The same settings with anything out of range put back to its default.</summary>
    T Checked();
}

/// <summary>A settings file that couldn't be used.</summary>
/// <param name="KeptAs">What the file is called now; null when it couldn't be renamed, and then it is never written over.</param>
public sealed record SettingsProblem(string Reason, string? KeptAs);

/// <summary>
/// The app's settings: read once at the start, changed in one place, and saved a moment after the last change.
/// </summary>
public sealed class SettingsKeeper<T> : IDisposable where T : class, ISettings<T>, new()
{
    public static readonly TimeSpan SaveAfter = TimeSpan.FromMilliseconds(400);

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        // People edit this file by hand.
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly ISettingsFile _file;
    private readonly ITimer _timer;
    private readonly Lock _gate = new();
    private bool _unsaved;

    public SettingsKeeper(ISettingsFile file, TimeProvider time)
    {
        _file = file;
        _timer = time.CreateTimer(_ => Flush(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        Current = Load();
    }

    public T Current { get; private set; }

    /// <summary>Why the saved settings weren't used, if they weren't. The user is told.</summary>
    public SettingsProblem? Problem { get; private set; }

    public event Action<T>? Changed;

    /// <summary>Saving failed. May come from any thread. The next change, or quitting, tries again.</summary>
    public event Action<Exception>? SaveFailed;

    /// <summary>Changes the settings at once and saves them shortly after.</summary>
    public void Change(Func<T, T> change)
    {
        T next = change(Current).Checked();
        if (next.Equals(Current))
            return;
        lock (_gate)
        {
            Current = next;
            _unsaved = true;
        }
        _timer.Change(SaveAfter, Timeout.InfiniteTimeSpan);
        Changed?.Invoke(next);
    }

    /// <summary>Saves now what hasn't been saved yet.</summary>
    public void Flush()
    {
        Exception? failure = null;
        lock (_gate)
        {
            bool mayWrite = Problem is not { KeptAs: null };
            if (!_unsaved || !mayWrite)
                return;
            try
            {
                _file.Write(JsonSerializer.Serialize(Current, Json) + "\n");
                _unsaved = false;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                failure = error;
            }
        }
        if (failure is not null)
            SaveFailed?.Invoke(failure);
    }

    private T Load()
    {
        try
        {
            if (_file.Read() is not { } text)
                return new T();
            T read = JsonSerializer.Deserialize<T>(text, Json) ?? throw new JsonException("The file holds no settings.");
            if (read.Version > T.CurrentVersion)
                throw new JsonException($"The file is from a newer version of the app (layout {read.Version}).");
            return read.Checked();
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            Problem = new SettingsProblem(error.Message, _file.SetAside());
            return new T();
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        Flush();
    }
}

/// <summary>Settings that are forgotten when the app closes, for the demo and the tests.</summary>
public sealed class MemorySettingsFile(string? text = null) : ISettingsFile
{
    public string? Text { get; private set; } = text;

    public string? Read() => Text;

    public void Write(string text) => Text = text;

    public string? SetAside() => "settings.json.unreadable";
}
