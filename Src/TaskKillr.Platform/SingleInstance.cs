using System.IO.Pipes;
using System.Runtime.InteropServices;
using TaskKillr.Core;

namespace TaskKillr.Platform;

/// <summary>One copy for each name: a mutex says whether one runs, and a pipe asks that one to show itself.</summary>
public sealed class SingleInstance(string name) : ISingleInstance
{
    private const string Show = "show";
    private const int AnyProcess = -1;

    private Mutex? _mutex;

    public bool TryBecomeFirst()
    {
        Mutex mutex = new(initiallyOwned: false, name + ".SingleInstance");
        try
        {
            if (!mutex.WaitOne(TimeSpan.Zero))
            {
                mutex.Dispose();
                return false;
            }
        }
        catch (AbandonedMutexException)
        {
            // The last copy crashed while holding it. It is ours now.
        }
        _mutex = mutex;
        return true;
    }

    public void ShowFirst()
    {
        // Windows lets only the program in front pass the front on. This one is, as it was just started.
        AllowSetForegroundWindow(AnyProcess);
        try
        {
            using NamedPipeClientStream client = new(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(TimeSpan.FromSeconds(2));
            using StreamWriter writer = new(client);
            writer.WriteLine(Show);
        }
        catch (Exception error) when (error is TimeoutException or IOException or UnauthorizedAccessException)
        {
            // The first copy is just starting or stopping. There is nothing to show.
        }
    }

    public Task ListenAsync(Action show, CancellationToken cancellationToken) => Task.Run(async () =>
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using NamedPipeServerStream server = new(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(cancellationToken);
                using StreamReader reader = new(server);
                if (await reader.ReadLineAsync(cancellationToken) == Show)
                    show();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(500, CancellationToken.None);
            }
        }
    }, CancellationToken.None);

    private string PipeName => name + ".Show";

    public void Dispose()
    {
        _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        _mutex = null;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
