namespace TaskKillr.Core;

/// <summary>Shows things outside the app. Tests use one that only writes down what was asked.</summary>
public interface IShellOpen
{
    /// <summary>Shows a folder, making it first if it isn't there.</summary>
    void Folder(string folder);

    /// <summary>Shows a file in its folder, picked.</summary>
    void File(string file);

    /// <summary>Opens a page of GitHub or of its command line. Anything else is refused.</summary>
    void GitHub(string address);
}
