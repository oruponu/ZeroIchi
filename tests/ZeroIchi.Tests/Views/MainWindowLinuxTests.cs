using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowLinuxTests
{
    [Fact]
    public Task Linux_KeepsInWindowMenuAndCaptionButtons() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true) { DataContext = CreateViewModel() };

        Assert.True(window.FindControl<Menu>("MainMenu")!.IsVisible);
        Assert.True(window.FindControl<StackPanel>("CaptionButtons")!.IsVisible);
        Assert.Null(NativeMenu.GetMenu(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Linux_LeavesTheShadowAreaTransparent() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true);

        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(window.Background);
        Assert.Equal(Colors.Transparent, brush.Color);
        Assert.Equal([WindowTransparencyLevel.Transparent], window.TransparencyLevelHint);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 8)]
    public Task Maximized_InsetsContentOnlyWhereTheWindowExtendsPastTheScreen(bool isLinux, double expected) => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow(isMacOS: false, isLinux) { DataContext = CreateViewModel() };
        window.Show();
        window.WindowState = WindowState.Maximized;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Thickness(expected), window.FindControl<DockPanel>("RootPanel")!.Margin);
        Assert.Equal(default, window.Padding);
        await HeadlessTestApp.CloseAsync(window);
    });

    [Fact]
    public Task Linux_KeepsContentInsideTheDrawnFrame() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true) { DataContext = CreateViewModel() };
        window.Show();
        var decorations = CreateDecorations(window);
        Dispatcher.UIThread.RunJobs();

        Assert.NotEqual(default, decorations.ShadowThickness);
        Assert.NotEqual(default, decorations.FrameThickness);
        Assert.Equal(decorations.ShadowThickness + decorations.FrameThickness, window.Padding);
        await HeadlessTestApp.CloseAsync(window);
    });

    [Fact]
    public Task Linux_DefaultSize_LeavesTheContentAsLargeAsOnWindows() => HeadlessTestApp.RunAsync(async () =>
    {
        var onWindows = new MainWindow(isMacOS: false);
        var window = new MainWindow(isMacOS: false, isLinux: true) { DataContext = CreateViewModel() };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(onWindows.Width, onWindows.Height), window.ClientSize.Deflate(window.Padding));
        await HeadlessTestApp.CloseAsync(window);
    });

    [Fact]
    public Task Linux_CutsOffContentThatIsWiderThanTheFrame() => RunWithThemeAsync(500, window =>
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();

        var inspector = window.FindControl<DockPanel>("RootPanel")!.GetVisualDescendants().OfType<Border>()
            .Last(border => border.Classes.Contains("pane"));
        var right = inspector.TranslatePoint(new Point(inspector.Bounds.Width, 0), window)!.Value.X;
        Assert.True(right > window.Width, $"The inspector ends at {right}.");

        var frame = window.Width - window.Padding.Right;
        Assert.True(IsInspectorAt(frame - 1));
        Assert.False(IsInspectorAt(frame + 1));

        bool IsInspectorAt(double x) =>
            (window.InputHitTest(new Point(x, 200)) as Visual)?.GetSelfAndVisualAncestors().Contains(inspector) == true;
    });

    [Fact]
    public Task Linux_FullScreen_FillsTheWindowWithTheColorOfTheFrame() => RunWithThemeAsync(900, window =>
    {
        var root = window.FindControl<DockPanel>("RootPanel")!;
        Assert.Null(root.Background);

        window.WindowState = WindowState.FullScreen;
        Dispatcher.UIThread.RunJobs();

        var frame = CreateDecorations(window).Template!.Build().Result.Underlay!.GetSelfAndVisualDescendants().OfType<Border>().Single();
        Assert.Equal(
            Assert.IsAssignableFrom<ISolidColorBrush>(frame.Background).Color,
            Assert.IsAssignableFrom<ISolidColorBrush>(root.Background).Color);
        Assert.Equal(new Point(0, 0), root.TranslatePoint(new Point(0, 0), window));
        Assert.Equal(window.ClientSize, root.Bounds.Size);

        window.WindowState = WindowState.Normal;
        Dispatcher.UIThread.RunJobs();
        Assert.Null(root.Background);
    });

    [Fact]
    public Task Linux_DecorationsDrawOnlyTheFrame() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true);

        var content = CreateDecorations(window).Template!.Build().Result;

        Assert.Null(content.Overlay);
        Assert.Null(content.FullscreenPopover);
        var parts = content.Underlay!.GetSelfAndVisualDescendants().ToList();
        Assert.Empty(parts.OfType<Button>());
        Assert.Empty(parts.OfType<TextBlock>());
        var frame = Assert.Single(parts.OfType<Border>());
        Assert.Equal(Color.Parse("#FF202020"), Assert.IsAssignableFrom<ISolidColorBrush>(frame.Background).Color);
        // The X11 backend would send presses on a title bar role to the window manager and hide double clicks
        Assert.DoesNotContain(parts, part => WindowDecorationProperties.GetElementRole(part) == WindowDecorationsElementRole.TitleBar);
        return Task.CompletedTask;
    });

    // The X11 backend draws decorations only for windows that extend their client area
    [Theory]
    [InlineData(typeof(AboutDialog))]
    [InlineData(typeof(ErrorDialog))]
    [InlineData(typeof(LicensesDialog))]
    [InlineData(typeof(SaveChangesDialog))]
    [InlineData(typeof(SettingsDialog))]
    public Task Linux_DialogsGetNoDrawnDecorations(Type dialogType) => HeadlessTestApp.RunAsync(() =>
    {
        var dialog = (Window)Activator.CreateInstance(dialogType)!;
        dialog.Styles.Add(new LinuxStyles());
        dialog.ApplyStyling();

        Assert.False(dialog.ExtendClientAreaToDecorationsHint);
        Assert.Equal(WindowDecorations.None, dialog.WindowDecorations);
        Assert.Equal(default, dialog.Padding);
        return Task.CompletedTask;
    });

    // The window has a template only with the theme
    private static Task RunWithThemeAsync(double width, Action<MainWindow> test) => HeadlessTestApp.RunAsync(async () =>
    {
        var theme = new FluentTheme();
        Application.Current!.Styles.Add(theme);
        var window = new MainWindow(isMacOS: false, isLinux: true) { DataContext = CreateViewModel(), Width = width, Height = 500 };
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

    // The headless platform never requests drawn decorations
    internal static WindowDrawnDecorations CreateDecorations(MainWindow window)
    {
        var decorations = new WindowDrawnDecorations();
        var enabledParts = AvaloniaPropertyRegistry.Instance.FindRegistered(decorations, "EnabledParts")!;
        decorations.SetValue(enabledParts, Enum.Parse(enabledParts.PropertyType, "All"));
        ((ISetLogicalParent)decorations).SetParent(window);
        decorations.ApplyStyling();
        return decorations;
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public Task AppliesLinuxStylesOnlyOnLinux(bool isLinux, int expected) => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false, isLinux);

        Assert.Equal(expected, window.Styles.OfType<LinuxStyles>().Count());
        return Task.CompletedTask;
    });

    [Fact]
    public Task Linux_UsesOpaquePopupBackgrounds() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true);

        AssertBrush("#FF323232", "MenuFlyoutPresenterBackground");
        AssertBrush("#FF323232", "ToolTipBackground");
        AssertBrush("#FF323232", "ComboBoxDropDownBackground");
        AssertBrush("#26FFFFFF", "MenuFlyoutPresenterBorderBrush");
        AssertBrush("#26FFFFFF", "ToolTipBorderBrush");
        AssertBrush("#26FFFFFF", "ComboBoxDropDownBorderBrush");
        return Task.CompletedTask;

        void AssertBrush(string expected, string key)
        {
            Assert.True(window.TryFindResource(key, window.ActualThemeVariant, out var resource), key);
            Assert.Equal(Color.Parse(expected), Assert.IsAssignableFrom<ISolidColorBrush>(resource).Color);
        }
    });

    [Fact]
    public Task Linux_CaptionButtonsAreRound() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true) { DataContext = CreateViewModel() };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var panel = window.FindControl<StackPanel>("CaptionButtons")!;
        var buttons = panel.Children.OfType<Button>().ToList();
        Assert.Equal(3, buttons.Count);
        Assert.All(buttons, button =>
        {
            Assert.Equal(new Size(24, 24), button.Bounds.Size);
            Assert.Equal(new CornerRadius(12), button.CornerRadius);
        });
        Assert.Equal(10, panel.Spacing);
        Assert.Equal(new Thickness(0, 0, 8, 0), panel.Margin);
        Assert.Equal(VerticalAlignment.Center, panel.VerticalAlignment);
        await HeadlessTestApp.CloseAsync(window);
    });

    [Theory]
    [InlineData(null, "#1AFFFFFF")]
    [InlineData(":pointerover", "#26FFFFFF")]
    [InlineData(":pressed", "#4DFFFFFF")]
    public Task Linux_CaptionButtonsShareTheirColors(string? state, string expected) => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true) { DataContext = CreateViewModel() };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var buttons = window.FindControl<StackPanel>("CaptionButtons")!.Children.OfType<Button>().ToList();
        Assert.Equal(3, buttons.Count);
        if (state is not null)
            buttons.ForEach(button => ((IPseudoClasses)button.Classes).Set(state, true));
        Dispatcher.UIThread.RunJobs();

        Assert.All(buttons, button =>
        {
            var presenter = button.GetVisualDescendants().OfType<ContentPresenter>()
                .Single(p => p.Name == "PART_ContentPresenter");
            Assert.Equal(Color.Parse(expected), Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Background).Color);
            Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Foreground).Color);
        });
        await HeadlessTestApp.CloseAsync(window);
    });
}
