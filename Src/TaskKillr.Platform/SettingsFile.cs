using System.Globalization;
using System.Text;
using TaskKillr.Core.Settings;

namespace TaskKillr.Platform;

/// <summary>settings.json on disk. It is written beside itself and then swapped, so a crash never leaves half a file.</summary>
public sealed class SettingsFile(string path, TimeProvider time) : ISettingsFile
{
    /// <summary>How many unusable files are kept. Older ones are deleted.</summary>
    public const int CopiesKept = 5;

    private readonly string _folder = Path.GetDirectoryName(path)!;
    private readonly string _name = Path.GetFileName(path);

    public string? Read()
    {
        DeleteLeftovers();
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public void Write(string text)
    {
        Directory.CreateDirectory(_folder);
        string temporary = $"{path}.{Environment.ProcessId}.tmp";
        File.WriteAllText(temporary, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temporary, path, overwrite: true);
    }

    public string? SetAside()
    {
        string name = $"{_name}.unreadable-{time.GetUtcNow().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)}";
        try
        {
            File.Move(path, Path.Combine(_folder, name), overwrite: true);
            DeleteLeftovers();
            return name;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Removes old unusable copies past the limit, and temporary files a crash left behind.</summary>
    private void DeleteLeftovers()
    {
        if (!Directory.Exists(_folder))
            return;
        IEnumerable<string> copies = Directory.GetFiles(_folder, _name + ".unreadable-*").OrderDescending(StringComparer.Ordinal).Skip(CopiesKept);
        foreach (string file in copies.Concat(Directory.GetFiles(_folder, _name + ".*.tmp")))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Still in use. The next start tries again.
            }
        }
    }
}
