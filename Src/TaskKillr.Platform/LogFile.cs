using System.Globalization;
using TaskKillr.Core.Diagnostics;

namespace TaskKillr.Platform;

/// <summary>
/// The log on disk, one line an entry, stamped in UTC. At 5 MB it becomes the older file and a new one starts, so there are never
/// more than two. A log that can't be written is skipped: it must never stop the app.
/// </summary>
public sealed class LogFile(string path, TimeProvider time, long maxBytes = LogFile.MaxBytes) : IDiagSink, IDisposable
{
    public const long MaxBytes = 5 * 1024 * 1024;

    private readonly Lock _gate = new();
    private StreamWriter? _writer;

    public string OlderPath { get; } = Path.ChangeExtension(path, ".1.log");

    public void Write(DiagLevel level, string scope, string message)
    {
        string line = string.Create(CultureInfo.InvariantCulture,
            $"{time.GetUtcNow():yyyy-MM-dd HH:mm:ss.fff}Z [{level.ToString().ToUpperInvariant()}] {scope}: {message}");
        lock (_gate)
        {
            try
            {
                _writer ??= Open();
                if (_writer.BaseStream.Length >= maxBytes)
                {
                    Close();
                    File.Move(path, OlderPath, overwrite: true);
                    _writer = Open();
                }
                _writer.WriteLine(line);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Close();
            }
        }
    }

    private StreamWriter Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };
    }

    private void Close()
    {
        try
        {
            _writer?.Dispose();
        }
        catch (IOException)
        {
            // The disk is full. What was written stays.
        }
        _writer = null;
    }

    public void Dispose()
    {
        lock (_gate)
            Close();
    }
}
