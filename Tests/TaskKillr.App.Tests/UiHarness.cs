using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Time.Testing;
using TaskKillr.App.Services;
using TaskKillr.App.ViewModels;
using TaskKillr.App.Views;
using TaskKillr.Core;
using TaskKillr.Core.Diagnostics;
using TaskKillr.Core.Processes;
using TaskKillr.Core.Settings;
using TaskKillr.Core.Updates;

namespace TaskKillr.App.Tests;

/// <summary>The real App (styles) on Avalonia's headless platform with Skia drawing.</summary>
public static class TestApp
{
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(TestApp)));

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    public static Task Run(Action test) => Session.Value.Dispatch(test, TestContext.Current.CancellationToken);
}

/// <summary>The real window on a machine made of fakes, driven with a mouse.</summary>
internal sealed class UiHarness : IDisposable
{
    public UiHarness(FakeMachine machine, MemorySettings? settings = null, FakeGitHub? gitHub = null, Copy copy = Copy.Installed, string pc = "DESK")
    {
        GitHub = gitHub ?? new FakeGitHub();
        Machine = machine;
        Settings = settings ?? new MemorySettings { Stored = AppSettings.Default with { OpenPage = "Unreal" } };
        Time = new FakeTimeProvider(FakeMachine.Now);
        Host = new AppHost(copy, null, new AppParts(new Machine(machine, machine, machine, new NoGames(), machine), GitHub, Settings, new NoDiagSink(), Updater, Shell, Time, pc));
        Settings.BeforeRead = Host.Settings.Flush;
        Running = new RunningApp(Host);
        Window.Show();
        Refresh();
    }

    public FakeMachine Machine { get; }
    public MemorySettings Settings { get; }
    public FakeGitHub GitHub { get; }
    public FakeShell Shell { get; } = new();
    public FakeUpdater Updater { get; } = new();
    public FakeTimeProvider Time { get; }
    public AppHost Host { get; }
    public RunningApp Running { get; }
    public MainWindowViewModel ViewModel => Running.Model;
    public MainWindow Window => Running.Window;

    public ProcessPageViewModel Page(Engine engine) => ViewModel.Pages.OfType<ProcessPageViewModel>().Single(p => p.Engine == engine);

    public void Refresh()
    {
        Task reading = ViewModel.RefreshAsync();
        Until(() => reading.IsCompleted);
        Settle();
    }

    public void ReadGitHub()
    {
        Task reading = ViewModel.Runners.ReadAsync();
        Until(() => reading.IsCompleted);
        Settle();
    }

    public void Until(Func<bool> done)
    {
        for (int i = 0; i < 500 && !done(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        done().Should().BeTrue("it should happen within five seconds");
    }

    public void Settle()
    {
        for (int i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    public void PointAt(Control control)
    {
        Window.MouseMove(Center(control), RawInputModifiers.None);
        Settle();
    }

    public void Click(Control control)
    {
        PointAt(control);
        Window.MouseDown(Center(control), MouseButton.Left, RawInputModifiers.None);
        Window.MouseUp(Center(control), MouseButton.Left, RawInputModifiers.None);
        Settle();
    }

    public void RightClick(Control control)
    {
        PointAt(control);
        Window.MouseDown(Center(control), MouseButton.Right, RawInputModifiers.None);
        Window.MouseUp(Center(control), MouseButton.Right, RawInputModifiers.None);
        Settle();
    }

    public void Resize(double width, double height)
    {
        (Window.Width, Window.Height) = (width, height);
        Settle();
    }

    public void Drag(Control control, double x, double y)
    {
        PointAt(control);
        Point from = Center(control);
        Window.MouseDown(from, MouseButton.Left, RawInputModifiers.None);
        for (int step = 1; step <= 4; step++)
        {
            Window.MouseMove(from + new Point(x, y) * (step / 4d), RawInputModifiers.LeftMouseButton);
            Settle();
        }
        Window.MouseUp(from + new Point(x, y), MouseButton.Left, RawInputModifiers.None);
        Settle();
    }

    /// <summary>The picture of a screen, when TASKKILLR_SHOTS names a folder.</summary>
    public void Shoot(string name)
    {
        if (Shots is not { } folder)
            return;
        Settle();
        Directory.CreateDirectory(folder);
        using WriteableBitmap frame = Window.CaptureRenderedFrame()!;
        frame.Save(Path.Combine(folder, name + ".png"), PngBitmapEncoderOptions.Default);
    }

    public static string? Shots => Environment.GetEnvironmentVariable("TASKKILLR_SHOTS") is { Length: > 0 } folder ? folder : null;

    public void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPressQwerty(key, modifiers);
        Window.KeyReleaseQwerty(key, modifiers);
        Settle();
    }

    public Button RailEntry(string title) => Window.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("page") && button.DataContext is PageViewModel page && page.Title == title);

    public void Open(string page) => Click(RailEntry(page));

    /// <summary>What the message bar says, from the top.</summary>
    public IReadOnlyList<string?> Messages => [.. Window.GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains("message")).Select(border => ((DockPanel)border.Child!).Children.OfType<TextBlock>().Single().Text)];

    public Control RowOf(int id) => Window.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext is ProcessRowViewModel row && row.Id == id);

    public Button KillButton(int id) => RowOf(id).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("kill") && b.Classes.Contains("danger"));

    public T Named<T>(string name) where T : Control => Window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    public Point Center(Control control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;

    public void Dispose()
    {
        Window.Close();
        Running.Dispose();
    }
}

internal sealed class FakeMachine : IProcessSource, IProcessKiller, IHeldFilesReader, IProjectFinder
{
    public static readonly DateTimeOffset Now = new(2026, 1, 2, 12, 0, 0, TimeSpan.Zero);
    private readonly List<ProcessRecord> _running = [];

    public ProcessRecord Add(int id, string name, int parent = 0, string? line = null, int upMinutes = 10, Func<ProcessRecord, ProcessRecord>? with = null)
    {
        var process = new ProcessRecord(new ProcessKey(id, Now.AddMinutes(-upMinutes).ToFileTime()), parent, name) { CommandLine = line ?? name };
        process = with?.Invoke(process) ?? process;
        lock (_running)
            _running.Add(process);
        return process;
    }

    public void End(int id)
    {
        lock (_running)
            _running.RemoveAll(p => p.Id == id);
    }

    public IReadOnlyList<int> Ids => [.. Read().Select(p => p.Id)];

    public int Reads { get; private set; }

    public IReadOnlyList<ProcessRecord> Read()
    {
        lock (_running)
        {
            Reads++;
            return [.. _running];
        }
    }

    public IReadOnlyDictionary<ProcessKey, KillResult> Kill(IReadOnlyList<ProcessKey> processes)
    {
        processes.ToList().ForEach(k => End(k.Id));
        return processes.ToDictionary(k => k, _ => KillResult.Killed);
    }

    public string? ProjectAt(string folder) => folder.EndsWith("Burrow", StringComparison.Ordinal) ? "burrow" : folder.Contains("Starfall") ? "starfall" : null;

    public IReadOnlyList<string> StartFolders(ProcessKey process) => process.Id == 13 ? [@"E:\Games\Burrow"] : [];

    public string? JobProject(ProcessRecord worker) => null;

    public bool KillElevated(IReadOnlyList<ProcessKey> processes) => throw new InvalidOperationException("Nothing here needs elevation.");

    public IReadOnlyList<ProcessKey> StillRunning(IReadOnlyList<ProcessKey> processes, TimeSpan wait) => [];

    public HeldFiles Read(ProcessKey process, CancellationToken cancellationToken) =>
        new([@"E:\Games\Starfall\Saved\Logs\Starfall.log", @"E:\Games\Starfall\Binaries\Win64\UnrealEditor-Starfall.dll"]);
}

internal sealed class NoGames : IGameFinder
{
    public Engine? EngineOf(string programPath, IReadOnlyList<string> projectFolders) => null;
}

internal sealed class MemorySettings(string? text = null) : ISettingsFile
{
    public string? Text { get; private set; } = text;

    /// <summary>Saving waits a moment. Looking at what is stored doesn't.</summary>
    public Action BeforeRead { get; set; } = () => { };

    public AppSettings Stored
    {
        get
        {
            BeforeRead();
            return new SettingsKeeper<AppSettings>(new MemorySettingsFile(Text), TimeProvider.System).Current;
        }
        init
        {
            MemorySettingsFile file = new();
            using (SettingsKeeper<AppSettings> keeper = new(file, TimeProvider.System))
                keeper.Change(_ => value);
            Text = file.Text;
        }
    }

    public string? Read() => Text;

    public void Write(string text) => Text = text;

    public string? SetAside() => "settings.json.unreadable-20270101T120000Z";
}

/// <summary>Writes down what it was asked to open, and opens nothing.</summary>
internal sealed class FakeShell : IShellOpen
{
    public List<string> Opened { get; } = [];

    public void Folder(string folder) => Opened.Add(folder);

    public void File(string file) => Opened.Add(file);

    public void GitHub(string address) => Opened.Add(address);
}

internal sealed class FakeUpdater : IUpdater
{
    public string? Offered { get; set; }
    public List<bool> Installs { get; } = [];
    public bool IsInstalled => true;

    public Task<string?> CheckAsync(CancellationToken cancellationToken) => Task.FromResult(Offered);

    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken) => Task.CompletedTask;

    public void InstallAfterExit(bool restart) => Installs.Add(restart);
}
