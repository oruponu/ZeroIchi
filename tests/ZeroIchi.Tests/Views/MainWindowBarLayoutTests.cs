using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZeroIchi.Localization;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowBarLayoutTests : IDisposable
{
    private const int FileLength = 0x10000;

    static MainWindowBarLayoutTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public MainWindowBarLayoutTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private Task RunAsync(double width, Func<MainWindowViewModel, MainWindow, Task> test, bool isLinux = false,
        bool useFluentTheme = false, bool isMacOS = false) => HeadlessTestApp.RunAsync(async () =>
    {
        var path = Path.Combine(_tempDir, "a.bin");
        File.WriteAllBytes(path, new byte[FileLength]);
        var vm = CreateViewModel();
        await vm.OpenFileAsync(path);
        var theme = new FluentTheme();
        if (useFluentTheme)
            Application.Current!.Styles.Add(theme);
        var window = new MainWindow(isMacOS, isLinux) { DataContext = vm, Width = width, Height = 500 };
        window.Show();
        RunLayout();
        try
        {
            await test(vm, window);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
            await HeadlessTestApp.CloseAsync(window);
            Application.Current!.Styles.Remove(theme);
        }
    });

    private Task RunAsync(double width, Action<MainWindowViewModel, MainWindow> test, bool isMacOS = false) =>
        RunAsync(width, (vm, window) =>
        {
            test(vm, window);
            return Task.CompletedTask;
        }, isMacOS: isMacOS);

    private static void RunLayout()
    {
        for (var i = 0; i < 2; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static Border OpenBar(MainWindowViewModel vm, MainWindow window, bool goToOffset)
    {
        (goToOffset ? vm.OpenGoToOffsetCommand : vm.OpenSearchCommand).Execute(null);
        RunLayout();
        return goToOffset ? window.GoToOffsetBar : window.SearchBar;
    }

    private static async Task ShowResultAsync(MainWindowViewModel vm, bool goToOffset)
    {
        if (goToOffset)
        {
            vm.GoToOffsetText = "FFFFFFFFFF";
            vm.GoToOffsetCommand.Execute(null);
            Assert.NotEmpty(vm.GoToOffsetError);
        }
        else
        {
            vm.SearchText = "00";
            await vm.SearchUpdate;
            vm.IsSearching = true;
            Assert.NotEmpty(vm.SearchStatusText);
        }
        RunLayout();
    }

    private static double EditorTop(MainWindow window) => window.HexView.TranslatePoint(default, window)!.Value.Y;

    private static Rect BoundsIn(Border bar, Control part) =>
        new(part.TranslatePoint(default, bar)!.Value, part.Bounds.Size);

    private static double RowBottom(MainWindow window)
    {
        var scrollable = (ILogicalScrollable)window.HexView;
        var rowHeight = scrollable.ScrollSize.Height;
        var dataTop = scrollable.Extent.Height - (FileLength / 16 + 1) * rowHeight;
        return dataTop + (window.HexView.CursorPosition / 16 + 1) * rowHeight - scrollable.Offset.Y;
    }

    [Theory]
    [InlineData(false, 1280, false, false, 756, 41)]
    [InlineData(true, 1280, false, false, 756, 41)]
    [InlineData(false, 1005, false, false, 481, 41)]
    [InlineData(true, 1005, false, false, 481, 41)]
    [InlineData(false, 1004, false, false, 480, 73)]
    [InlineData(true, 1004, false, false, 480, 73)]
    [InlineData(false, 600, false, false, 200, 73)]
    [InlineData(true, 600, false, false, 200, 73)]
    [InlineData(false, 1027, true, false, 481, 41)]
    [InlineData(true, 1027, true, false, 481, 41)]
    [InlineData(false, 1026, true, false, 480, 73)]
    [InlineData(true, 1026, true, false, 480, 73)]
    [InlineData(false, 1005, false, true, 481, 45)]
    [InlineData(true, 1005, false, true, 481, 45)]
    [InlineData(false, 600, false, true, 200, 77)]
    [InlineData(true, 600, false, true, 200, 77)]
    public Task Bars_TakeARowAboveTheColumnHeaders(bool goToOffset, double windowWidth, bool isLinux,
        bool useFluentTheme, double editorWidth, double expectedHeight) => RunAsync(windowWidth, async (vm, window) =>
    {
        var closedTop = EditorTop(window);
        var closedHeight = window.HexView.Bounds.Height;

        var bar = OpenBar(vm, window, goToOffset);
        await ShowResultAsync(vm, goToOffset);

        Assert.Equal(editorWidth, window.EditorPane.Bounds.Width);
        Assert.Equal(new Rect(0, 0, editorWidth - 2, expectedHeight), bar.Bounds);
        Assert.Equal(closedTop + expectedHeight, EditorTop(window));

        var parts = bar.GetLogicalDescendants().OfType<Control>()
            .Where(c => c is TextBox or Button || c is TextBlock { Parent: Grid })
            .Select(c => BoundsIn(bar, c))
            .ToList();
        Assert.All(parts, part => Assert.True(new Rect(bar.Bounds.Size).Contains(part), $"{part} is outside the bar"));
        for (var i = 0; i < parts.Count; i++)
        {
            for (var j = i + 1; j < parts.Count; j++)
                Assert.False(parts[i].Intersects(parts[j]), $"{parts[i]} overlaps {parts[j]}");
        }

        vm.CloseOverlayCommand.Execute(null);
        RunLayout();
        Assert.Equal(closedTop, EditorTop(window));
        Assert.Equal(closedHeight, window.HexView.Bounds.Height);
    }, isLinux, useFluentTheme);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Bars_HaveOnlyADividerBelow(bool isMacOS) => RunAsync(1280, (vm, window) =>
    {
        foreach (var goToOffset in (bool[])[false, true])
        {
            var bar = OpenBar(vm, window, goToOffset);

            Assert.Null(bar.Background);
            Assert.Equal(default, bar.BoxShadow);
            Assert.Equal(default, bar.CornerRadius);
            Assert.Equal(new Thickness(0, 0, 0, 1), bar.BorderThickness);
            Assert.Equal(Color.Parse("#15FFFFFF"), Assert.IsAssignableFrom<ISolidColorBrush>(bar.BorderBrush).Color);
        }
    }, isMacOS);

    [Theory]
    [InlineData(1280)]
    [InlineData(1005)]
    [InlineData(1004)]
    [InlineData(600)]
    public Task LongText_DoesNotMoveTheButtons(double windowWidth) => RunAsync(windowWidth, async (vm, window) =>
    {
        foreach (var goToOffset in (bool[])[false, true])
        {
            var bar = OpenBar(vm, window, goToOffset);
            var closeButton = bar.GetLogicalDescendants().OfType<Button>().Last();
            var barBounds = bar.Bounds;
            var buttonBounds = BoundsIn(bar, closeButton);

            await ShowResultAsync(vm, goToOffset);

            Assert.Equal(barBounds, bar.Bounds);
            Assert.Equal(buttonBounds, BoundsIn(bar, closeButton));
        }
    });

    [Fact]
    public Task LongError_LeavesRoomForTheInput() => RunAsync(1005, async (vm, window) =>
    {
        Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        try
        {
            var bar = OpenBar(vm, window, goToOffset: true);
            await ShowResultAsync(vm, goToOffset: true);

            var error = bar.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Text == vm.GoToOffsetError);
            Assert.True(error.TextLayout.TextLines[0].HasCollapsed);
            Assert.InRange(error.Bounds.Width, 0, 170);
            Assert.True(window.GoToOffsetTextBox.Bounds.Width >= 120, $"{window.GoToOffsetTextBox.Bounds.Width}");
        }
        finally
        {
            Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo("ja"));
        }
    });

    [Theory]
    [InlineData(1280, false)]
    [InlineData(1280, true)]
    [InlineData(600, false)]
    [InlineData(600, true)]
    public Task SwitchingBars_DoesNotMoveTheBytes(double windowWidth, bool fromGoToOffset) => RunAsync(windowWidth, (vm, window) =>
    {
        var scrollable = (IScrollable)window.HexView;
        OpenBar(vm, window, fromGoToOffset);
        scrollable.Offset = new Vector(0, scrollable.Extent.Height);
        RunLayout();
        var top = EditorTop(window);
        var offset = scrollable.Offset.Y;
        Assert.Equal(scrollable.Extent.Height - scrollable.Viewport.Height, offset);

        OpenBar(vm, window, !fromGoToOffset);

        Assert.Equal(top, EditorTop(window));
        Assert.Equal(offset, scrollable.Offset.Y);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task OpeningABar_KeepsTheCursorRowVisible(bool goToOffset) => RunAsync(1280, (vm, window) =>
    {
        var scrollable = (IScrollable)window.HexView;
        vm.CursorPosition = 0x5000;
        RunLayout();
        Assert.Equal(scrollable.Viewport.Height, RowBottom(window));

        OpenBar(vm, window, goToOffset);

        Assert.Equal(scrollable.Viewport.Height, RowBottom(window));
    });

    [Fact]
    public Task CursorMovedWhileTheBarOpens_IsVisible() => RunAsync(1280, (vm, window) =>
    {
        vm.IsSearchVisible = true;
        vm.CursorPosition = 0x5000;
        RunLayout();

        Assert.Equal(((IScrollable)window.HexView).Viewport.Height, RowBottom(window));
    });

    [Theory]
    [InlineData(0)]
    [InlineData(100000)]
    public Task OpeningABar_WhileTheCursorIsOutOfView_KeepsTheOffset(double offset) => RunAsync(1280, (vm, window) =>
    {
        var scrollable = (IScrollable)window.HexView;
        vm.CursorPosition = 0x5000;
        RunLayout();
        scrollable.Offset = new Vector(0, offset);
        RunLayout();
        var before = scrollable.Offset.Y;

        OpenBar(vm, window, goToOffset: false);

        Assert.Equal(before, scrollable.Offset.Y);
    });

    [Fact]
    public Task SwitchingBars_WhileTheCursorRowIsCutOff_KeepsTheOffset() => RunAsync(1280, (vm, window) =>
    {
        var scrollable = (IScrollable)window.HexView;
        OpenBar(vm, window, goToOffset: false);
        vm.CursorPosition = 0x5000;
        RunLayout();
        scrollable.Offset = scrollable.Offset.WithY(scrollable.Offset.Y - 10);
        RunLayout();
        var before = scrollable.Offset.Y;
        Assert.Equal(scrollable.Viewport.Height + 10, RowBottom(window));

        OpenBar(vm, window, goToOffset: true);

        Assert.Equal(before, scrollable.Offset.Y);
    });

    [Fact]
    public Task OpeningABar_KeepsTheHorizontalOffset() => RunAsync(700, (vm, window) =>
    {
        var scrollable = (IScrollable)window.HexView;
        vm.CursorPosition = 0x5000;
        RunLayout();
        scrollable.Offset = scrollable.Offset.WithX(200);
        RunLayout();

        OpenBar(vm, window, goToOffset: false);

        Assert.Equal(200, scrollable.Offset.X);
        Assert.Equal(scrollable.Viewport.Height, RowBottom(window));
    });

    [Fact]
    public Task Folding_KeepsTheFocusAndTheOffset() => RunAsync(1280, (vm, window) =>
    {
        var scrollable = (IScrollable)window.HexView;
        var bar = OpenBar(vm, window, goToOffset: false);
        scrollable.Offset = new Vector(0, 1000);
        RunLayout();
        Assert.Equal(41, bar.Bounds.Height);

        window.SidePanels.Restore(540, 240);
        RunLayout();
        Assert.Equal(73, bar.Bounds.Height);
        Assert.Equal(1000, scrollable.Offset.Y);
        Assert.Same(window.SearchTextBox, window.FocusManager?.GetFocusedElement());

        window.SidePanels.Restore(260, 240);
        RunLayout();
        Assert.Equal(41, bar.Bounds.Height);
        Assert.Equal(1000, scrollable.Offset.Y);
    });

    [Fact]
    public Task Tab_MovesThroughTheSearchBarInOrder() => RunAsync(600, (vm, window) =>
    {
        var bar = OpenBar(vm, window, goToOffset: false);
        var buttons = bar.GetLogicalDescendants().OfType<Button>().ToList();
        Control[] expected =
        [
            window.SearchTextBox,
            buttons.Single(b => b.Content as string == "Hex"),
            buttons.Single(b => b.Content as string == "UTF-8"),
            buttons.Single(b => b.Command == vm.FindPreviousCommand),
            buttons.Single(b => b.Command == vm.FindNextCommand),
            buttons.Single(b => b.Command == vm.CloseSearchCommand),
        ];

        foreach (var control in expected)
        {
            Assert.Same(control, window.FocusManager?.GetFocusedElement());
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            RunLayout();
        }
    });
}
