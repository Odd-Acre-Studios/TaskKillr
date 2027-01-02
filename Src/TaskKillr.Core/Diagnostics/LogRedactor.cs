using System.Text.RegularExpressions;

namespace TaskKillr.Core.Diagnostics;

/// <summary>
/// Masks what would identify a person or open a door: the user's folder, email addresses, addresses on a private network, and
/// anything that looks like a secret.
/// </summary>
public static partial class LogRedactor
{
    public static string Redact(string text)
    {
        // Folders first, so a name inside a path is masked whole.
        text = UserFolder().Replace(text, "%USERPROFILE%");
        text = Email().Replace(text, "<email>");
        text = PrivateAddress().Replace(text, "<private-address>");
        return HideSecrets(text);
    }

    /// <summary>Masks only what looks like a secret, for text whose reader needs the folders and addresses in it.</summary>
    public static string HideSecrets(string text)
    {
        text = Token().Replace(text, "<secret>");
        return NamedSecret().Replace(text, match => match.Groups["name"].Value + "<secret>");
    }

    /// <summary>C:\Users\name. Spaces belong to the name when the path goes on after it. Public is nobody's folder.</summary>
    [GeneratedRegex(@"(?i)\b[a-z]:[\\/]+users[\\/]+(?!public\b)(?:[^\\/""'<>|:*?\r\n]+(?=[\\/])|[^\\/\s""'<>|:*?]+)")]
    private static partial Regex UserFolder();

    [GeneratedRegex(@"(?i)\b[a-z0-9._%+-]+@[a-z0-9.-]+\.[a-z]{2,}\b")]
    private static partial Regex Email();

    [GeneratedRegex(@"\b(?:10\.\d{1,3}|192\.168|172\.(?:1[6-9]|2\d|3[01]))\.\d{1,3}\.\d{1,3}\b")]
    private static partial Regex PrivateAddress();

    /// <summary>GitHub tokens, and a bearer token wherever it stands.</summary>
    [GeneratedRegex(@"\b(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,})\b|(?<=(?i:bearer)\s+)[^\s,;""']+")]
    private static partial Regex Token();

    /// <summary>Also as the end of a longer name, such as sshPassword. In quotes, everything up to the closing one is the value.</summary>
    [GeneratedRegex(@"(?i)(?<name>\b[\w-]*(?:password|passwd|passphrase|secret|token|api[_-]?key|access[_-]?key|authorization)""?\s*[=:]\s*""?)(?!bearer\s)(?:(?<="")[^""\r\n]+|[^\s,;&""']+)")]
    private static partial Regex NamedSecret();
}
