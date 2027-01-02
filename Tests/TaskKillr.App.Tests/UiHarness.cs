using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Time.Testing;
using TaskKillr.App.Screens;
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

    public static AppBuilder BuildAvaloniaApp() => Stage.BuildAvaloniaApp();

    public static Task Run(Action test) => Session.Value.Dispatch(test, TestContext.Current.CancellationToken);
}

/// <summary>The app on a stage, driven with a mouse, keys and a clock.</summary>
internal sealed class UiHarness : Stage
{
    public UiHarness(PretendMachine machine, MemorySettings? settings = null, PretendGitHub? gitHub = null, Copy copy = Copy.Installed, string pc = "DESK")
        : this(new PretendWorld(machine, gitHub), settings ?? new MemorySettings { Stored = AppSettings.Default with { OpenPage = "Unreal" } }, copy, pc, new FakeTimeProvider(PretendMachine.Now))
    {
    }

    private UiHarness(PretendWorld world, MemorySettings settings, Copy copy, string pc, FakeTimeProvider time)
        : base(new StageSetup(copy, Settings: settings.Text, Pc: pc, World: () => world), time)
    {
        Time = time;
        Settings = settings;
        settings.Follow(SettingsFile, Host.Settings.Flush);
        Refresh();
    }

    public PretendMachine Machine => World.Machine;
    public PretendGitHub GitHub => World.GitHub;
    public MemorySettings Settings { get; }
    public FakeTimeProvider Time { get; }
    public MainWindowViewModel ViewModel => Model;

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

    public void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPressQwerty(key, modifiers);
        Window.KeyReleaseQwerty(key, modifiers);
        Settle();
    }

    public void Type(string text)
    {
        Window.KeyTextInput(text);
        Settle();
    }

    public Button RailEntry(string title) => Window.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("page") && button.DataContext is PageViewModel page && page.Title == title);

    public void Open(string page) => Click(RailEntry(page));

    /// <summary>What the message bar says, from the top.</summary>
    public IReadOnlyList<string?> Messages => [.. Window.GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains("message")).Select(border => ((DockPanel)border.Child!).Children.OfType<TextBlock>().Single().Text)];

    public Control RowOf(int id) => Window.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext is ProcessRowViewModel row && row.Id == id);

    public Button KillButton(int id) => RowOf(id).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("kill") && b.Classes.Contains("danger"));

    public Point Center(Control control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;
}

/// <summary>What is in the settings file, from one start of the app to the next.</summary>
internal sealed class MemorySettings(string? text = null)
{
    private PretendSettingsFile _file = new(text);
    private Action _save = () => { };

    public string? Text => _file.Text;

    public AppSettings Stored
    {
        get
        {
            // Saving waits a moment. Looking at what is stored doesn't.
            _save();
            return new SettingsKeeper<AppSettings>(new MemorySettingsFile(Text), TimeProvider.System).Current;
        }
        init
        {
            MemorySettingsFile file = new();
            using (SettingsKeeper<AppSettings> keeper = new(file, TimeProvider.System))
                keeper.Change(_ => value);
            _file = new PretendSettingsFile(file.Text);
        }
    }

    /// <summary>From now on this is the file that the running app writes.</summary>
    public void Follow(PretendSettingsFile file, Action save) => (_file, _save) = (file, save);
}
