namespace TaskKillr.Core;

/// <summary>Which copy of the app this is. It decides where data goes and what the title says.</summary>
public enum Copy
{
    Installed,

    /// <summary>Unpacked from the portable zip. Its data is beside the program.</summary>
    Portable,

    /// <summary>Any other real copy, such as one run from a build folder.</summary>
    Dev,

    /// <summary>Made-up data. Keeps nothing.</summary>
    Demo,
}
