using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TaskKillr.App.Services;
using TaskKillr.App.ViewModels;
using TaskKillr.App.Views;
using TaskKillr.Core;

namespace TaskKillr.App.Screens;

/// <summary>How the app on a <see cref="Stage"/> starts.</summary>
/// <param name="World">Makes what only this app has outside it. Null for the usual.</param>
internal sealed record StageSetup(Copy Copy = Copy.Installed, double Width = 1280, double Height = 800, double Scaling = 1, string? Settings = null,
    bool SettingsLocked = false, string Pc = "DESK", Func<PretendWorld>? World = null);

/// <summary>The real window on a pretend world, drawn in memory. No window opens, and nothing on the PC is touched.</summary>
internal class Stage : IDisposable
{
    public Stage(StageSetup setup, TimeProvider? time = null)
    {
        SettingsFile = new PretendSettingsFile(setup.Settings) { IsLocked = setup.SettingsLocked };
        Updater.IsInstalled = setup.Copy is Copy.Installed or Copy.Portable;
        World = setup.World?.Invoke() ?? new PretendWorld();
        Host = World.CreateHost(setup, this, time ?? new StoppedClock());
        Running = new RunningApp(Host);
        if (setup.Width != 1280 || setup.Height != 800)
            (Window.Width, Window.Height) = (setup.Width, setup.Height);
        Window.Show();
        if (setup.Scaling != 1)
            Window.SetRenderScaling(setup.Scaling);
        Settle();
    }

    /// <summary>The app drawn by Skia, without a screen.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    public PretendShell Shell { get; } = new();
    public PretendUpdater Updater { get; } = new();
    public PretendAutoStart AutoStart { get; } = new();
    public PretendLog Log { get; } = new();
    public PretendSettingsFile SettingsFile { get; }
    public PretendWorld World { get; }
    public AppHost Host { get; }
    public RunningApp Running { get; }
    public MainWindow Window => Running.Window;
    public MainWindowViewModel Model => Running.Model;

    /// <summary>Lets everything that is waiting happen, and draws.</summary>
    public void Settle()
    {
        for (int i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>Lets a tooltip or menu finish appearing. Avalonia times those by the real clock.</summary>
    public void WaitForFades()
    {
        for (int i = 0; i < 10; i++)
        {
            Settle();
            Thread.Sleep(30);
        }
    }

    public IEnumerable<T> All<T>() where T : Control => Window.GetVisualDescendants().OfType<T>();

    public T Named<T>(string name) where T : Control => All<T>().Single(control => control.Name == name);

    /// <summary>Saves what the window shows as a PNG.</summary>
    public void Shoot(string path)
    {
        Settle();
        using WriteableBitmap frame = Window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Nothing was drawn.");
        frame.Save(path, PngBitmapEncoderOptions.Default);
    }

    /// <summary>Closes the window and ends the app, as the real one does.</summary>
    public void Dispose()
    {
        Window.Close();
        Running.Dispose();
    }
}
