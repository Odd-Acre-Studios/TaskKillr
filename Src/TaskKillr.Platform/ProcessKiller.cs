using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using TaskKillr.Core.Processes;

namespace TaskKillr.Platform;

/// <summary>
/// Ends processes with the user's own rights, or through Windows' own <c>taskkill</c> when an administrator is needed.
/// </summary>
/// <remarks>
/// TaskKillr itself never runs elevated. Elevating taskkill rather than a copy of this app means the prompt names a
/// program signed by Microsoft, and nothing in a folder the user can write to ever gets administrator rights.
/// </remarks>
public sealed class ProcessKiller : IProcessKiller
{
    public IReadOnlyDictionary<ProcessKey, KillResult> Kill(IReadOnlyList<ProcessKey> processes) =>
        processes.ToDictionary(p => p, KillOne);

    private static KillResult KillOne(ProcessKey key)
    {
        using SafeProcessHandle process = Native.OpenProcess(Native.Terminate | Native.QueryLimited | Native.Synchronize, false, key.Id);
        if (process.IsInvalid)
            return Marshal.GetLastPInvokeError() == Native.AccessDenied ? KillResult.Denied : KillResult.Gone;
        if (!Is(process, key) || Ended(process))
            return KillResult.Gone;
        if (Native.TerminateProcess(process, 1))
            return KillResult.Killed;
        // Windows also answers "access denied" for a process already on its way out.
        return Native.WaitForSingleObject(process, 200) == 0 ? KillResult.Gone : KillResult.Denied;
    }

    public bool KillElevated(IReadOnlyList<ProcessKey> processes)
    {
        // Windows doesn't reuse an id while someone holds a handle to the process, so holding these keeps each id
        // meaning the same process however long the prompt stays open.
        List<SafeProcessHandle> held = new List<SafeProcessHandle>();
        try
        {
            ProcessStartInfo start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"))
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            start.ArgumentList.Add("/F");
            foreach (ProcessKey key in processes)
            {
                SafeProcessHandle process = Native.OpenProcess(Native.QueryLimited, false, key.Id);
                held.Add(process);
                if (process.IsInvalid ? Marshal.GetLastPInvokeError() != Native.AccessDenied : !Is(process, key))
                    continue; // ended meanwhile
                start.ArgumentList.Add("/PID");
                start.ArgumentList.Add(key.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            if (start.ArgumentList.Count == 1)
                return true;
            using Process? taskkill = Process.Start(start);
            taskkill?.WaitForExit(TimeSpan.FromSeconds(15));
            return true;
        }
        catch (Win32Exception refused) when (refused.NativeErrorCode == Native.Canceled)
        {
            return false;
        }
        finally
        {
            held.ForEach(h => h.Dispose());
        }
    }

    public IReadOnlyList<ProcessKey> StillRunning(IReadOnlyList<ProcessKey> processes, TimeSpan wait)
    {
        long until = Environment.TickCount64 + (long)wait.TotalMilliseconds;
        return [.. processes.Where(key =>
        {
            using SafeProcessHandle process = Native.OpenProcess(Native.QueryLimited | Native.Synchronize, false, key.Id);
            if (process.IsInvalid)
                return Marshal.GetLastPInvokeError() == Native.AccessDenied && StillListed(key, until);
            return Is(process, key) && Native.WaitForSingleObject(process, (uint)Math.Max(0, until - Environment.TickCount64)) != 0;
        })];
    }

    // For a process Windows won't let us open or wait on.
    private static bool StillListed(ProcessKey key, long until)
    {
        while (true)
        {
            try
            {
                using Process process = Process.GetProcessById(key.Id);
            }
            catch (ArgumentException)
            {
                return false;
            }
            if (Environment.TickCount64 >= until)
                return true;
            Thread.Sleep(100);
        }
    }

    private static bool Is(SafeProcessHandle process, ProcessKey key) =>
        Native.GetProcessTimes(process, out long created, out _, out _, out _) && created == key.Started;

    private static bool Ended(SafeProcessHandle process) => Native.WaitForSingleObject(process, 0) == 0;
}
