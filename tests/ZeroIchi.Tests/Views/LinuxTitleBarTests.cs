using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class LinuxTitleBarTests
{
    [Fact]
    public Task DoubleClick_TogglesMaximized() => RunAsync(window =>
    {
        var point = EmptyPoint(window);

        Click(window, point);
        Assert.Equal(WindowState.Normal, window.WindowState);
        Click(window, point);
        Assert.Equal(WindowState.Maximized, window.WindowState);
    });

    [Fact]
    public Task DoubleClick_WhenMaximized_Restores() => RunAsync(window =>
    {
        window.WindowState = WindowState.Maximized;
        Dispatcher.UIThread.RunJobs();
        var point = EmptyPoint(window);

        Click(window, point);
        Click(window, point);

        Assert.Equal(WindowState.Normal, window.WindowState);
    });

    [Fact]
    public Task DoubleClick_OutsideLinux_IsLeftToThePlatform() => RunAsync(window =>
    {
        var point = EmptyPoint(window);

        Click(window, point);
        Click(window, point);

        Assert.Equal(WindowState.Normal, window.WindowState);
    }, isLinux: false);

    [Fact]
    public Task RightDoubleClick_DoesNothing() => RunAsync(window =>
    {
        var point = EmptyPoint(window);

        Click(window, point, MouseButton.Right);
        Click(window, point, MouseButton.Right);

        Assert.Equal(WindowState.Normal, window.WindowState);
    });

    [Fact]
    public Task RightClickBeforeADoubleClick_DoesNotCount() => RunAsync(window =>
    {
        var point = EmptyPoint(window);

        Click(window, point, MouseButton.Right);
        Click(window, point);
        Assert.Equal(WindowState.Normal, window.WindowState);
        Click(window, point);
        Assert.Equal(WindowState.Maximized, window.WindowState);
    });

    [Fact]
    public Task PressAfterADrag_IsNotADoubleClick() => RunAsync(window =>
    {
        var point = EmptyPoint(window);

        window.MouseDown(point, MouseButton.Left);
        window.MouseMove(point + new Point(12, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(point, MouseButton.Left);
        Click(window, point);

        Assert.Equal(WindowState.Normal, window.WindowState);
    });

    [Fact]
    public Task Drag_StartsTheMoveOnceAfterTheThreshold() => RunAsync(window =>
    {
        var moves = CountMoves(window);
        var point = EmptyPoint(window);

        window.MouseDown(point, MouseButton.Left);
        window.MouseMove(point + new Point(3, 3), RawInputModifiers.LeftMouseButton);
        Assert.Equal(0, moves());

        window.MouseMove(point + new Point(12, 0), RawInputModifiers.LeftMouseButton);
        window.MouseMove(point + new Point(30, 0), RawInputModifiers.LeftMouseButton);
        Assert.Equal(1, moves());
    });

    [Fact]
    public Task MovingAfterTheRelease_DoesNotStartAMove() => RunAsync(window =>
    {
        var moves = CountMoves(window);
        var point = EmptyPoint(window);

        Click(window, point);
        window.MouseMove(point + new Point(30, 0));

        Assert.Equal(0, moves());
    });

    [Fact]
    public Task MovingWithoutTheButtonAfterALostRelease_DoesNotStartAMove() => RunAsync(window =>
    {
        var moves = CountMoves(window);
        var point = EmptyPoint(window);

        window.MouseDown(point, MouseButton.Left);
        window.MouseMove(point + new Point(12, 0));
        window.MouseMove(point + new Point(30, 0), RawInputModifiers.LeftMouseButton);

        Assert.Equal(0, moves());
    });

    [Fact]
    public Task PressOnMenuOrButton_IsNotATitleBarPress() => RunAsync(window =>
    {
        var moves = CountMoves(window);
        // Outside the rounded corner of the first item, where the menu itself takes the press
        var menuCorner = window.MainMenu.TranslatePoint(new Point(0.5, 0.5), window)!.Value;
        var maximize = window.CaptionButtons.Children[1];

        foreach (var point in (Point[])[menuCorner, Center(window.FileMenu, window), Center(maximize, window)])
        {
            window.MouseDown(point, MouseButton.Left);
            window.MouseMove(point + new Point(0, 12), RawInputModifiers.LeftMouseButton);
            window.MouseUp(point + new Point(0, 12), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal(0, moves());
        Assert.Equal(WindowState.Normal, window.WindowState);
    });

    // Events in an open menu travel through the menu to the title bar
    [Fact]
    public Task PressInAnOpenMenu_IsNotATitleBarPress() => RunAsync(window =>
    {
        var moves = CountMoves(window);
        window.FileMenu.Open();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var separator = window.FileMenu.Items.OfType<Separator>().First();
        var point = Center(separator, window);
        Assert.NotEmpty(((Visual)window.InputHitTest(point)!).GetVisualAncestors().OfType<OverlayPopupHost>());

        Click(window, point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseMove(point + new Point(12, 0), RawInputModifiers.LeftMouseButton);

        Assert.Equal(0, moves());
        Assert.Equal(WindowState.Normal, window.WindowState);
    });

    [Fact]
    public Task Press_KeepsTheKeyboardFocus() => RunAsync(window =>
    {
        window.HexView.Focus();

        Click(window, EmptyPoint(window));

        Assert.Same(window.HexView, window.FocusManager?.GetFocusedElement());
    });

    private static Task RunAsync(Action<MainWindow> test, bool isLinux = true) => HeadlessTestApp.RunAsync(async () =>
    {
        // Menus open inside the window only when the theme gives it an overlay layer
        var theme = new FluentTheme();
        Application.Current!.Styles.Add(theme);
        var window = new MainWindow(isMacOS: false, isLinux) { DataContext = CreateViewModel(), Width = 900, Height = 500 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            test(window);
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(window);
            Application.Current!.Styles.Remove(theme);
        }
    });

    private static Func<int> CountMoves(MainWindow window)
    {
        var moves = 0;
        LinuxTitleBar.Attach(window.TitleBar, _ => moves++, () => { });
        return () => moves;
    }

    // Right of the menu and left of the centred title
    private static Point EmptyPoint(MainWindow window) =>
        window.MainMenu.TranslatePoint(new Point(window.MainMenu.Bounds.Width + 20, 16), window)!.Value;

    private static Point Center(Visual target, MainWindow window) =>
        target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;

    private static void Click(MainWindow window, Point point, MouseButton button = MouseButton.Left)
    {
        window.MouseDown(point, button);
        window.MouseUp(point, button);
        Dispatcher.UIThread.RunJobs();
    }
}
