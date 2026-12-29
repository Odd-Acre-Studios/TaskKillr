using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TaskKillr.Platform;

/// <summary>The Win32 calls TaskKillr makes.</summary>
internal static unsafe class Native
{
    public const uint Terminate = 0x0001;
    public const uint DuplicateHandles = 0x0040;
    public const uint QueryInformation = 0x0400;
    public const uint QueryLimited = 0x1000;
    public const uint Synchronize = 0x00100000;
    public const int AccessDenied = 5;
    public const int InvalidParameter = 87;
    public const int Cancelled = 1223;
    public const uint InfoLengthMismatch = 0xC0000004;

    [DllImport("ntdll.dll")]
    public static extern uint NtQuerySystemInformation(int kind, void* buffer, int length, out int needed);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern uint QueryDosDevice(string drive, char* target, int length);

    [DllImport("ntdll.dll")]
    public static extern uint NtQueryInformationProcess(SafeProcessHandle process, int kind, void* buffer, int length, out int needed);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool TerminateProcess(SafeProcessHandle process, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, char* name, ref int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ReadProcessMemory(SafeProcessHandle process, nint at, void* to, nint size, out nint read);

    [DllImport("kernel32.dll")]
    public static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DuplicateHandle(SafeProcessHandle from, nint handle, nint to, out SafeFileHandle copy, uint access, bool inherit, uint options);

    [DllImport("kernel32.dll")]
    public static extern uint GetFileType(SafeFileHandle file);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern uint GetFinalPathNameByHandle(SafeFileHandle file, char* path, uint length, uint flags);

    [DllImport("iphlpapi.dll")]
    public static extern uint GetExtendedTcpTable(void* table, ref int size, bool sorted, int family, int kind, uint reserved);

    [DllImport("iphlpapi.dll")]
    public static extern uint GetExtendedUdpTable(void* table, ref int size, bool sorted, int family, int kind, uint reserved);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern uint PdhOpenQuery(string? source, nint user, out nint query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern uint PdhAddEnglishCounter(nint query, string path, nint user, out nint counter);

    [DllImport("pdh.dll")]
    public static extern uint PdhCollectQueryData(nint query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern uint PdhGetFormattedCounterArray(nint counter, uint format, ref int size, out int count, void* items);

    [DllImport("pdh.dll")]
    public static extern uint PdhCloseQuery(nint query);
}
