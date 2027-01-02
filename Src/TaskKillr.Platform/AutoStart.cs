using Microsoft.Win32;
using TaskKillr.Core;

namespace TaskKillr.Platform;

/// <summary>Start with Windows, as a value under the user's Run key. Only for installed copies: any other may be gone tomorrow.</summary>
public sealed class AutoStart(string exe, string runKey = AutoStart.RunKey, string approvedKey = AutoStart.ApprovedKey) : IAutoStart
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Where Task Manager notes what the user turned off. An odd first byte means off.</summary>
    public const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private const string Name = "TaskKillr";

    private string Command => $"\"{exe}\"";

    public bool IsOn => Read(runKey) is string;

    public bool IsBlockedByWindows => Read(approvedKey) is byte[] { Length: > 0 } state && state[0] % 2 == 1;

    public void Turn(bool on)
    {
        if (on)
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(runKey, writable: true);
            key.SetValue(Name, Command);
        }
        else
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(runKey, writable: true);
            key?.DeleteValue(Name, throwOnMissingValue: false);
        }
    }

    /// <summary>For when this program is uninstalled: another copy of the app keeps its own entry.</summary>
    public void Forget()
    {
        if (Read(runKey) is string command && command == Command)
            Turn(false);
    }

    /// <summary>Points Windows at this program again, in case the app was installed somewhere else since.</summary>
    public void KeepCurrent()
    {
        if (Read(runKey) is string command && command != Command)
            Turn(true);
    }

    private object? Read(string path)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(path);
        return key?.GetValue(Name);
    }
}
