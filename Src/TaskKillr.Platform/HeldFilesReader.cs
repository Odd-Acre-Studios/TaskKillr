using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using TaskKillr.Core.Processes;

namespace TaskKillr.Platform;

/// <summary>The files a process has open, and the libraries it has loaded: what stops a build from replacing them.</summary>
public sealed unsafe class HeldFilesReader : IHeldFilesReader
{
    private const int ProcessHandleInformation = 51;
    private const int Disk = 1;
    private const uint SameAccess = 2;
    private const int MaxStuck = 5;
    private static readonly TimeSpan PerHandle = TimeSpan.FromMilliseconds(250);

    [StructLayout(LayoutKind.Sequential)]
    private struct Entry
    {
        public nint Handle;
        public nuint HandleCount;
        public nuint PointerCount;
        public uint Access;
        public uint Type;
        public uint Attributes;
        public uint Reserved;
    }

    public HeldFiles Read(ProcessKey key, CancellationToken cancellationToken)
    {
        using SafeProcessHandle process = Native.OpenProcess(Native.QueryInformation | Native.DuplicateHandles, false, key.Id);
        if (process.IsInvalid)
        {
            return new HeldFiles([], Marshal.GetLastPInvokeError() == Native.AccessDenied
                ? "Windows only shows this process's files to an administrator."
                : "The process has ended.");
        }
        if (!Native.GetProcessTimes(process, out long created, out _, out _, out _) || created != key.Started)
            return new HeldFiles([], "The process has ended.");

        (List<string> open, bool partial) = OpenFiles(process, cancellationToken);
        IEnumerable<string> loaded = Libraries(key.Id);
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        string[] files = [.. open.Order(StringComparer.OrdinalIgnoreCase).Concat(loaded.Order(StringComparer.OrdinalIgnoreCase))
            .Where(f => !f.StartsWith(windows, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase)];
        return new HeldFiles(files, partial ? "Some files couldn't be read." : null);
    }

    private static IEnumerable<string> Libraries(int id)
    {
        try
        {
            using Process process = Process.GetProcessById(id);
            return [.. process.Modules.Cast<ProcessModule>().Select(m => m.FileName).OfType<string>()];
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException)
        {
            return [];
        }
    }

    private static (List<string> Files, bool Partial) OpenFiles(SafeProcessHandle process, CancellationToken cancellationToken)
    {
        uint fileType = FileType.Value;
        if (Handles(process) is not { } all || fileType == 0)
            return ([], true);

        Namer names = new Namer(process);
        List<string> files = new List<string>();
        int stuck = 0;
        try
        {
            foreach (Entry entry in all)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.Type != fileType)
                    continue;
                // Asking about a pipe someone is reading from can block for good, so each question has a time limit on a
                // thread of its own; one that doesn't answer is left behind and a new one carries on.
                if (names.Ask(entry.Handle, PerHandle, out string? path))
                {
                    if (path is not null)
                        files.Add(path);
                    continue;
                }
                if (++stuck >= MaxStuck)
                    break;
                names = new Namer(process);
            }
        }
        finally
        {
            names.Stop();
        }
        return (files, stuck > 0);
    }

    private static Entry[]? Handles(SafeProcessHandle process)
    {
        int size = 64 * 1024;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            byte[] data = new byte[size];
            fixed (byte* buffer = data)
            {
                uint status = Native.NtQueryInformationProcess(process, ProcessHandleInformation, buffer, size, out int needed);
                if (status == 0)
                    return new ReadOnlySpan<Entry>(buffer + 16, (int)*(nuint*)buffer).ToArray();
                if (status != Native.InfoLengthMismatch)
                    return null;
                size = Math.Max(size * 2, needed + 16 * 1024);
            }
        }
        return null;
    }

    // Windows numbers its kinds of handle differently from version to version: open a file and see what it's called.
    private static readonly Lazy<uint> FileType = new(() =>
    {
        using FileStream own = new FileStream(Environment.ProcessPath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using SafeProcessHandle self = Native.OpenProcess(Native.QueryInformation, false, Environment.ProcessId);
        nint handle = own.SafeFileHandle.DangerousGetHandle();
        return Handles(self)?.FirstOrDefault(h => h.Handle == handle).Type ?? 0;
    });

    private sealed class Namer
    {
        private readonly SafeProcessHandle _process;
        private readonly SemaphoreSlim _question = new(0);
        private readonly SemaphoreSlim _answer = new(0);
        private nint _handle;
        private string? _path;
        private volatile bool _stop;

        public Namer(SafeProcessHandle process)
        {
            // Its own handle: this thread can outlive the read that started it.
            _process = Native.OpenProcess(Native.DuplicateHandles, false, GetId(process));
            new Thread(Work) { IsBackground = true, Name = "Held files" }.Start();
        }

        public bool Ask(nint handle, TimeSpan limit, out string? path)
        {
            _handle = handle;
            _question.Release();
            bool answered = _answer.Wait(limit);
            path = answered ? _path : null;
            if (!answered)
                _stop = true;
            return answered;
        }

        public void Stop()
        {
            _stop = true;
            _question.Release();
        }

        private void Work()
        {
            using (_process)
            {
                while (true)
                {
                    _question.Wait();
                    if (_stop)
                        return;
                    _path = Name(_handle);
                    _answer.Release();
                    if (_stop)
                        return;
                }
            }
        }

        private string? Name(nint handle)
        {
            if (!Native.DuplicateHandle(_process, handle, Native.GetCurrentProcess(), out SafeFileHandle copy, 0, false, SameAccess))
                return null;
            using (copy)
            {
                if (Native.GetFileType(copy) != Disk)
                    return null;
                char* text = stackalloc char[2048];
                uint length = Native.GetFinalPathNameByHandle(copy, text, 2048, 0);
                if (length is 0 or >= 2048)
                    return null;
                string path = new(text, 0, (int)length);
                return path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + path[8..]
                    : path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
            }
        }

        [DllImport("kernel32.dll")]
        private static extern int GetProcessId(SafeProcessHandle process);

        private static int GetId(SafeProcessHandle process) => GetProcessId(process);
    }
}
