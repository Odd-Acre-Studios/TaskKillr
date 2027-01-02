using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using TaskKillr.Core.Processes;

namespace TaskKillr.Platform;

/// <summary>
/// Every process in one call to Windows, which needs no rights over any of them. Paths and command lines take a handle
/// to each process and never change, so they are read once and remembered.
/// </summary>
public sealed unsafe class ProcessReader : IProcessSource, IDisposable
{
    private const int SystemProcessInformation = 5;
    private const int SystemProcessIdInformation = 88;
    private const int ProcessCommandLineInformation = 60;

    private readonly Lock _gate = new();
    private readonly GpuMemoryReader _gpu = new();
    private Dictionary<ProcessKey, (string? Path, string? CommandLine)> _details = [];
    private int _size = 1024 * 1024;

    // SYSTEM_PROCESS_INFORMATION on 64-bit Windows, up to the last field used.
    [StructLayout(LayoutKind.Explicit)]
    private struct Entry
    {
        [FieldOffset(0)] public uint Next;
        [FieldOffset(4)] public uint Threads;
        [FieldOffset(8)] public long PrivateWorkingSet;
        [FieldOffset(32)] public long Created;
        [FieldOffset(40)] public long UserTime;
        [FieldOffset(48)] public long KernelTime;
        [FieldOffset(56)] public ushort NameLength;
        [FieldOffset(64)] public char* Name;
        [FieldOffset(80)] public nint Id;
        [FieldOffset(88)] public nint ParentId;
        [FieldOffset(96)] public uint Handles;
    }

    public IReadOnlyList<ProcessRecord> Read()
    {
        lock (_gate)
        {
            Dictionary<int, List<string>> ports = PortReader.Read();
            Dictionary<int, long> gpu = _gpu.Read();
            List<ProcessRecord> result = new List<ProcessRecord>(400);
            Dictionary<ProcessKey, (string?, string?)> details = new Dictionary<ProcessKey, (string?, string?)>();

            byte* buffer = Snapshot();
            try
            {
                for (byte* at = buffer; ;)
                {
                    Entry* entry = (Entry*)at;
                    int id = (int)entry->Id;
                    if (id > 4) // not Idle or System
                    {
                        ProcessKey key = new ProcessKey(id, entry->Created);
                        string name = new(entry->Name, 0, entry->NameLength / sizeof(char));
                        (string? path, string? line) = _details.TryGetValue(key, out (string? Path, string? Line) known) ? known : Details(key);
                        // A process can be caught before Windows has filled these in: keep asking while it's new.
                        if (path is not null && line is not null || DateTime.UtcNow - key.StartedUtc > TimeSpan.FromSeconds(10))
                            details[key] = (path, line);
                        result.Add(new ProcessRecord(key, (int)entry->ParentId, name)
                        {
                            Path = path,
                            CommandLine = line,
                            CpuTime = TimeSpan.FromTicks(entry->UserTime + entry->KernelTime),
                            Memory = entry->PrivateWorkingSet,
                            GpuMemory = gpu.GetValueOrDefault(id),
                            Handles = (int)entry->Handles,
                            Threads = (int)entry->Threads,
                            Ports = ports.TryGetValue(id, out List<string>? open) ? open : [],
                        });
                    }
                    if (entry->Next == 0)
                        break;
                    at += entry->Next;
                }
            }
            finally
            {
                NativeMemory.Free(buffer);
            }
            _details = details;
            return result;
        }
    }

    private byte* Snapshot()
    {
        while (true)
        {
            byte* buffer = (byte*)NativeMemory.Alloc((nuint)_size);
            uint status = Native.NtQuerySystemInformation(SystemProcessInformation, buffer, _size, out int needed);
            if (status == 0)
                return buffer;
            NativeMemory.Free(buffer);
            if (status != Native.InfoLengthMismatch)
                throw new InvalidOperationException($"Windows would not list processes (0x{status:X8}).");
            _size = Math.Max(needed, _size) + 256 * 1024;
        }
    }

    private static (string? Path, string? CommandLine) Details(ProcessKey key)
    {
        using SafeProcessHandle process = Native.OpenProcess(Native.QueryLimited, false, key.Id);
        if (process.IsInvalid || !Native.GetProcessTimes(process, out long created, out _, out _, out _) || created != key.Started)
            return (ProtectedPath(key.Id), null);

        string? path = null;
        char* name = stackalloc char[2048];
        int length = 2048;
        if (Native.QueryFullProcessImageName(process, 0, name, ref length))
            path = new string(name, 0, length);

        string? line = null;
        _ = Native.NtQueryInformationProcess(process, ProcessCommandLineInformation, null, 0, out int needed);
        if (needed > 0)
        {
            byte[] data = new byte[needed];
            fixed (byte* buffer = data)
            {
                // A UNICODE_STRING whose text follows it in the same buffer.
                if (Native.NtQueryInformationProcess(process, ProcessCommandLineInformation, buffer, needed, out _) == 0)
                    line = new string(*(char**)(buffer + 8), 0, *(ushort*)buffer / sizeof(char));
            }
        }
        return (path, line);
    }

    // Windows tells anyone where a program is, even one run by another account that can't be opened.
    private static string? ProtectedPath(int id)
    {
        char* name = stackalloc char[2048];
        ImageName query = new ImageName { Id = id, MaximumLength = 2048 * sizeof(char), Name = name };
        if (Native.NtQuerySystemInformation(SystemProcessIdInformation, &query, sizeof(ImageName), out _) != 0)
            return null;
        // \Device\HarddiskVolume3\... rather than C:\...
        string path = new(name, 0, query.Length / sizeof(char));
        foreach ((string device, string drive) in Drives.Value)
        {
            if (path.StartsWith(device, StringComparison.OrdinalIgnoreCase))
                return drive + path[device.Length..];
        }
        return null;
    }

    private static readonly Lazy<IReadOnlyList<(string Device, string Drive)>> Drives = new(() =>
    {
        List<(string, string)> found = new List<(string, string)>();
        char* target = stackalloc char[512];
        for (char letter = 'A'; letter <= 'Z'; letter++)
        {
            if (Native.QueryDosDevice($"{letter}:", target, 512) != 0)
                found.Add((new string(target) + "\\", $"{letter}:\\"));
        }
        return found;
    });

    // SYSTEM_PROCESS_ID_INFORMATION on 64-bit Windows.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct ImageName
    {
        [FieldOffset(0)] public nint Id;
        [FieldOffset(8)] public ushort Length;
        [FieldOffset(10)] public ushort MaximumLength;
        [FieldOffset(16)] public char* Name;
    }

    public void Dispose() => _gpu.Dispose();
}

/// <summary>The ports each process listens on.</summary>
internal static unsafe class PortReader
{
    private const int V4 = 2;
    private const int V6 = 23;
    private const int TcpListeners = 3;
    private const int UdpOwners = 1;

    public static Dictionary<int, List<string>> Read()
    {
        Dictionary<int, SortedSet<(int Port, bool Udp)>> found = new Dictionary<int, SortedSet<(int Port, bool Udp)>>();
        // Row sizes and the offsets of the local port and the owner's id, from the MIB_*ROW_OWNER_PID structures.
        Add(found, udp: false, V4, row: 24, port: 8, owner: 20);
        Add(found, udp: false, V6, row: 56, port: 20, owner: 52);
        Add(found, udp: true, V4, row: 12, port: 4, owner: 8);
        Add(found, udp: true, V6, row: 28, port: 20, owner: 24);
        return found.ToDictionary(f => f.Key, f => f.Value.OrderBy(p => p.Udp).ThenBy(p => p.Port)
            .Select(p => p.Udp ? p.Port + "/udp" : p.Port.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList());
    }

    private static void Add(Dictionary<int, SortedSet<(int, bool)>> found, bool udp, int family, int row, int port, int owner)
    {
        int size = 0;
        _ = Query(null, ref size);
        for (int attempt = 0; attempt < 4 && size > 0; attempt++)
        {
            size += 4096; // the table can grow between the two calls
            byte* table = (byte*)NativeMemory.Alloc((nuint)size);
            try
            {
                if (Query(table, ref size) != 0)
                    continue;
                int count = *(int*)table;
                for (int i = 0; i < count; i++)
                {
                    byte* at = table + 4 + i * row;
                    int number = (at[port] << 8) | at[port + 1]; // network byte order
                    int id = *(int*)(at + owner);
                    if (!found.TryGetValue(id, out SortedSet<(int, bool)>? ports))
                        found[id] = ports = [];
                    ports.Add((number, udp));
                }
                return;
            }
            finally
            {
                NativeMemory.Free(table);
            }
        }

        uint Query(byte* table, ref int length) => udp
            ? Native.GetExtendedUdpTable(table, ref length, false, family, UdpOwners, 0)
            : Native.GetExtendedTcpTable(table, ref length, false, family, TcpListeners, 0);
    }
}

/// <summary>Dedicated GPU memory per process, from the counters Task Manager reads. Empty where Windows has none.</summary>
internal sealed unsafe class GpuMemoryReader : IDisposable
{
    private const uint Large = 0x00000400;
    private const uint MoreData = 0x800007D2;

    private nint _query;
    private readonly nint _counter;

    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        public char* Name;
        public uint Status;
        public long Value;
    }

    public GpuMemoryReader()
    {
        if (Native.PdhOpenQuery(null, 0, out _query) != 0)
            _query = 0;
        else if (Native.PdhAddEnglishCounter(_query, @"\GPU Process Memory(*)\Dedicated Usage", 0, out _counter) != 0)
            Dispose();
    }

    public Dictionary<int, long> Read()
    {
        Dictionary<int, long> used = new Dictionary<int, long>();
        if (_query == 0 || Native.PdhCollectQueryData(_query) != 0)
            return used;
        int size = 0;
        if (Native.PdhGetFormattedCounterArray(_counter, Large, ref size, out _, null) != MoreData || size <= 0)
            return used;
        byte[] data = new byte[size];
        fixed (byte* buffer = data)
        {
            if (Native.PdhGetFormattedCounterArray(_counter, Large, ref size, out int count, buffer) != 0)
                return used;
            Item* items = (Item*)buffer;
            for (int i = 0; i < count; i++)
            {
                // "pid_1234_luid_0x..._phys_0", one per GPU.
                ReadOnlySpan<char> name = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(items[i].Name);
                if (items[i].Status > 1 || !name.StartsWith("pid_"))
                    continue;
                name = name[4..];
                int end = name.IndexOf('_');
                if (end > 0 && int.TryParse(name[..end], out int id))
                    used[id] = used.GetValueOrDefault(id) + items[i].Value;
            }
        }
        return used;
    }

    public void Dispose()
    {
        if (_query != 0)
            _ = Native.PdhCloseQuery(_query);
        _query = 0;
    }
}
