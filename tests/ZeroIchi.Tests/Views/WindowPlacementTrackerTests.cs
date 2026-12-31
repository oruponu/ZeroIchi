using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using ZeroIchi.Models;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class WindowPlacementTrackerTests
{
    static WindowPlacementTrackerTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static Window CreateWindow() => new() { Width = 1280, Height = 720 };

    private static async Task<WindowPlacement?> ShowAndCloseAsync(Window window, InMemoryWindowPlacementStore store, Action whileShown)
    {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        whileShown();
        Dispatcher.UIThread.RunJobs();
        await HeadlessTestApp.CloseAsync(window);
        return store.Placement;
    }

    [Fact]
    public Task SavedPlacement_IsRestoredBeforeTheWindowIsShown() => HeadlessTestApp.RunAsync(() =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore { Placement = new WindowPlacement(100, 50, 800, 600, IsMaximized: false) };

        WindowPlacementTracker.Attach(window, store);

        Assert.Equal(new PixelPoint(100, 50), window.Position);
        Assert.Equal(800, window.Width);
        Assert.Equal(600, window.Height);
        Assert.Equal(WindowState.Normal, window.WindowState);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SavedMaximizedPlacement_RestoresTheMaximizedState() => HeadlessTestApp.RunAsync(() =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore { Placement = new WindowPlacement(100, 50, 800, 600, IsMaximized: true) };

        WindowPlacementTracker.Attach(window, store);

        Assert.Equal(WindowState.Maximized, window.WindowState);
        Assert.Equal(800, window.Width);
        return Task.CompletedTask;
    });

    [Fact]
    public Task NoSavedPlacement_KeepsTheDefaultSize() => HeadlessTestApp.RunAsync(() =>
    {
        var window = CreateWindow();

        WindowPlacementTracker.Attach(window, new InMemoryWindowPlacementStore());

        Assert.Equal(1280, window.Width);
        Assert.Equal(720, window.Height);
        Assert.Equal(WindowStartupLocation.Manual, window.WindowStartupLocation);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SavedPlacementOffTheScreens_CentersTheWindowWithTheSavedSize() => HeadlessTestApp.RunAsync(() =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore { Placement = new WindowPlacement(-3000, 50, 800, 600, IsMaximized: false) };

        WindowPlacementTracker.Attach(window, store);

        Assert.Equal(WindowStartupLocation.CenterScreen, window.WindowStartupLocation);
        Assert.Equal(800, window.Width);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Closing_SavesTheCurrentPositionAndSize() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore();
        WindowPlacementTracker.Attach(window, store);

        var saved = await ShowAndCloseAsync(window, store, () =>
        {
            window.Position = new PixelPoint(200, 100);
            window.Width = 900;
            window.Height = 700;
        });

        Assert.Equal(new WindowPlacement(200, 100, 900, 700, IsMaximized: false), saved);
    });

    [Fact]
    public Task ClosingWhileMaximized_SavesTheBoundsFromBeforeMaximizing() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore();
        WindowPlacementTracker.Attach(window, store);

        var saved = await ShowAndCloseAsync(window, store, () =>
        {
            window.Position = new PixelPoint(200, 100);
            Dispatcher.UIThread.RunJobs();
            window.WindowState = WindowState.Maximized;
            window.Position = new PixelPoint(0, 0);
            window.Width = 1920;
        });

        Assert.Equal(new WindowPlacement(200, 100, 1280, 720, IsMaximized: true), saved);
    });

    [Fact]
    public Task MaximizedBoundsReportedBeforeTheStateChanges_AreNotSavedAsTheNormalBounds() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore();
        WindowPlacementTracker.Attach(window, store);

        var saved = await ShowAndCloseAsync(window, store, () =>
        {
            window.Position = new PixelPoint(200, 100);
            Dispatcher.UIThread.RunJobs();
            window.Position = new PixelPoint(-11, -11);
            window.Width = 2560;
            window.WindowState = WindowState.Maximized;
        });

        Assert.Equal(new WindowPlacement(200, 100, 1280, 720, IsMaximized: true), saved);
    });

    [Fact]
    public Task RestoredBoundsReportedBeforeTheStateChanges_AreSavedAsTheNormalBounds() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore();
        WindowPlacementTracker.Attach(window, store);

        var saved = await ShowAndCloseAsync(window, store, () =>
        {
            window.WindowState = WindowState.Maximized;
            Dispatcher.UIThread.RunJobs();
            window.Position = new PixelPoint(300, 150);
            window.WindowState = WindowState.Normal;
        });

        Assert.Equal(new WindowPlacement(300, 150, 1280, 720, IsMaximized: false), saved);
    });

    // macOS reports the full-screen bounds first and changes the state only after the animation ends
    private static void EnterFullScreenLikeMacOS(Window window)
    {
        window.Position = new PixelPoint(0, 0);
        window.Width = 1920;
        window.Height = 1080;
        Dispatcher.UIThread.RunJobs();
        window.WindowState = WindowState.FullScreen;
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task ClosingWhileFullScreen_SavesTheBoundsFromBeforeFullScreen() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore();
        WindowPlacementTracker.Attach(window, store);

        var saved = await ShowAndCloseAsync(window, store, () =>
        {
            window.Position = new PixelPoint(200, 100);
            Dispatcher.UIThread.RunJobs();
            EnterFullScreenLikeMacOS(window);
        });

        Assert.Equal(new WindowPlacement(200, 100, 1280, 720, IsMaximized: false), saved);
    });

    [Fact]
    public Task ClosingAfterLeavingFullScreen_SavesTheBoundsFromBeforeFullScreen() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore();
        WindowPlacementTracker.Attach(window, store);

        var saved = await ShowAndCloseAsync(window, store, () =>
        {
            window.Position = new PixelPoint(200, 100);
            Dispatcher.UIThread.RunJobs();
            EnterFullScreenLikeMacOS(window);
            window.Position = new PixelPoint(200, 100);
            window.Width = 1280;
            window.Height = 720;
            Dispatcher.UIThread.RunJobs();
            window.WindowState = WindowState.Normal;
        });

        Assert.Equal(new WindowPlacement(200, 100, 1280, 720, IsMaximized: false), saved);
    });

    [Fact]
    public Task ClosingWhileFullScreenFromMaximized_SavesTheMaximizedState() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore();
        WindowPlacementTracker.Attach(window, store);

        var saved = await ShowAndCloseAsync(window, store, () =>
        {
            window.Position = new PixelPoint(200, 100);
            Dispatcher.UIThread.RunJobs();
            window.WindowState = WindowState.Maximized;
            window.Position = new PixelPoint(0, 30);
            window.Width = 1920;
            window.Height = 1050;
            Dispatcher.UIThread.RunJobs();
            EnterFullScreenLikeMacOS(window);
        });

        Assert.Equal(new WindowPlacement(200, 100, 1280, 720, IsMaximized: true), saved);
    });

    [Fact]
    public Task ClosingWhileMinimizedFromMaximized_SavesTheMaximizedState() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore();
        WindowPlacementTracker.Attach(window, store);

        var saved = await ShowAndCloseAsync(window, store, () =>
        {
            window.Position = new PixelPoint(200, 100);
            Dispatcher.UIThread.RunJobs();
            window.WindowState = WindowState.Maximized;
            window.WindowState = WindowState.Minimized;
            window.Position = new PixelPoint(-32000, -32000);
        });

        Assert.Equal(new WindowPlacement(200, 100, 1280, 720, IsMaximized: true), saved);
    });

    [Fact]
    public Task ClosingWhileMinimizedFromNormal_SavesTheNormalState() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore();
        WindowPlacementTracker.Attach(window, store);

        var saved = await ShowAndCloseAsync(window, store, () =>
        {
            window.Position = new PixelPoint(200, 100);
            Dispatcher.UIThread.RunJobs();
            window.WindowState = WindowState.Minimized;
            window.Position = new PixelPoint(-32000, -32000);
        });

        Assert.Equal(new WindowPlacement(200, 100, 1280, 720, IsMaximized: false), saved);
    });

    private static readonly WindowPlacement PlacementWithPanelWidths =
        new(100, 50, 1280, 720, IsMaximized: false, StructureWidth: 360, InspectorWidth: 300);

    [Fact]
    public Task SavedPanelWidths_AreRestored() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow { DataContext = CreateViewModel() };
        var store = new InMemoryWindowPlacementStore { Placement = PlacementWithPanelWidths };

        WindowPlacementTracker.Attach(window, store, window.SidePanels);

        Assert.Equal((360, 300), (window.SidePanels.StructureWidth, window.SidePanels.InspectorWidth));
        return Task.CompletedTask;
    });

    [Fact]
    public Task PlacementWithoutPanelWidths_KeepsTheDefaultPanelWidths() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow { DataContext = CreateViewModel() };
        var store = new InMemoryWindowPlacementStore { Placement = new WindowPlacement(100, 50, 800, 600, IsMaximized: false) };

        WindowPlacementTracker.Attach(window, store, window.SidePanels);

        Assert.Equal((260, 240), (window.SidePanels.StructureWidth, window.SidePanels.InspectorWidth));
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.MaxValue)]
    public Task HugeSavedPanelWidths_StillOpenTheWindow(double width) => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow { DataContext = CreateViewModel() };
        var store = new InMemoryWindowPlacementStore
        {
            Placement = PlacementWithPanelWidths with { StructureWidth = width, InspectorWidth = width },
        };
        WindowPlacementTracker.Attach(window, store, window.SidePanels);

        await ShowAndCloseAsync(window, store, () =>
            Assert.InRange(window.HexView.Bounds.Width, 100, 1280));
    });

    [Fact]
    public Task Closing_SavesTheRememberedPanelWidths() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow(isMacOS: false) { DataContext = CreateViewModel() };
        var store = new InMemoryWindowPlacementStore { Placement = PlacementWithPanelWidths };
        WindowPlacementTracker.Attach(window, store, window.SidePanels);

        var saved = await ShowAndCloseAsync(window, store, () =>
        {
            window.Width = 660;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((160, 276), (window.StructurePane.Bounds.Width, window.InspectorPane.Bounds.Width));
        });

        Assert.Equal(PlacementWithPanelWidths with { Width = 660 }, saved);
    });

    [Fact]
    public Task SavedFontSize_IsRestored() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow { DataContext = CreateViewModel() };
        var store = new InMemoryWindowPlacementStore { Placement = PlacementWithPanelWidths with { EditorFontSize = 20 } };

        WindowPlacementTracker.Attach(window, store, window.SidePanels, window.HexView);

        Assert.Equal(20, window.HexView.FontSize);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(null)]
    [InlineData(0.0)]
    [InlineData(7.0)]
    [InlineData(33.0)]
    public Task MissingOrUnusableFontSize_IsTheDefault(double? fontSize) => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow { DataContext = CreateViewModel() };
        var store = new InMemoryWindowPlacementStore { Placement = PlacementWithPanelWidths with { EditorFontSize = fontSize } };

        WindowPlacementTracker.Attach(window, store, window.SidePanels, window.HexView);

        Assert.Equal(13, window.HexView.FontSize);
        Assert.Equal((360, 300), (window.SidePanels.StructureWidth, window.SidePanels.InspectorWidth));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Closing_SavesTheFontSize() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow { DataContext = CreateViewModel() };
        var store = new InMemoryWindowPlacementStore();
        WindowPlacementTracker.Attach(window, store, window.SidePanels, window.HexView);

        var saved = await ShowAndCloseAsync(window, store, () => window.HexView.FontSize = 18);

        Assert.Equal(18, saved!.EditorFontSize);
    });

    [Fact]
    public Task FailingToSave_DoesNotThrow() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = CreateWindow();
        var store = new InMemoryWindowPlacementStore { SaveException = new IOException("The file is locked.") };
        WindowPlacementTracker.Attach(window, store);

        Assert.Null(await ShowAndCloseAsync(window, store, () => { }));
    });
}
