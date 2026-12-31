using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZeroIchi.Localization;
using ZeroIchi.Models.Buffers;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowInspectorTests : IDisposable
{
    private const string LongestDouble = "-1.7976931348623157E+308";

    static MainWindowInspectorTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));
    private readonly StubClipboardService _clipboard = new();

    public MainWindowInspectorTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private Task RunAsync(Action<MainWindow> test, bool? isMacOS = null) => RunAsync((window, _) =>
    {
        test(window);
        return Task.CompletedTask;
    }, isMacOS);

    private Task RunAsync(Func<MainWindow, MainWindowViewModel, Task> test, bool? isMacOS = null) => HeadlessTestApp.RunAsync(async () =>
    {
        var path = Path.Combine(_tempDir, "a.bin");
        File.WriteAllBytes(path, [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xEF, 0xFF]);
        var vm = CreateViewModel(clipboard: _clipboard);
        await vm.OpenFileAsync(path);
        var theme = new FluentTheme();
        Application.Current!.Styles.Add(theme);
        var window = isMacOS is { } mac ? new MainWindow(mac) : new MainWindow();
        window.DataContext = vm;
        window.Width = 1280;
        window.Height = 720;
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            await test(window, vm);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
            await HeadlessTestApp.CloseAsync(window);
            Application.Current!.Styles.Remove(theme);
        }
    });

    private Task RunWhileSavingAsync(Action<MainWindow, MainWindowViewModel> test) => RunAsync(async (window, vm) =>
    {
        GatedByteBuffer? gate = null;
        vm.SaveBusyDelay = TimeSpan.Zero;
        vm.OnBytesDeleted(0, 1, cursorPositionAfter: 0);
        vm.Document!.SaveSourceWrapper = source => gate = new GatedByteBuffer(source);
        var save = vm.SaveFileCommand.ExecuteAsync(null);
        try
        {
            await HeadlessTestApp.WaitUntilAsync(() => gate is not null && vm.SaveProgressText.Length > 0);
            test(window, vm);
        }
        finally
        {
            gate?.OpenAll();
            await save;
            await vm.SaveCompletion;
        }
    });

    private static bool IsLongestDoubleCut(MainWindow window) =>
        window.InspectorPane.GetVisualDescendants().OfType<TextBlock>()
            .Single(text => text.Text == LongestDouble)
            .TextLayout.TextLines[0].HasCollapsed;

    private static Button RowOf(MainWindow window, string label) =>
        window.InspectorPane.GetVisualDescendants().OfType<Button>()
            .Single(button => button.DataContext is InspectorRow row && row.Label == label);

    private static Point CenterOf(MainWindow window, Visual target) =>
        target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;

    private static void Click(MainWindow window, Visual target)
    {
        window.MouseDown(CenterOf(window, target), MouseButton.Left);
        window.MouseUp(CenterOf(window, target), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Press(MainWindow window, Key key, PhysicalKey physicalKey)
    {
        window.KeyPress(key, RawInputModifiers.None, physicalKey, null);
        window.KeyRelease(key, RawInputModifiers.None, physicalKey, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static double CopyIconOpacity(Button row) =>
        row.GetVisualDescendants().OfType<PathIcon>().Single().Opacity;

    private static object? FocusedElement(MainWindow window) => window.FocusManager?.GetFocusedElement();

    private static List<Control> StatusBarItems(MainWindow window) =>
        [.. Assert.IsType<DockPanel>(window.InsertModeIndicator.Parent).Children
            .Where(item => item.IsVisible)
            .OrderBy(item => item.Bounds.Left)];

    private static void AssertNoOverlap(List<Control> items) =>
        Assert.All(items.Zip(items.Skip(1)), pair => Assert.True(pair.First.Bounds.Right <= pair.Second.Bounds.Left,
            $"{pair.First.Bounds} overlaps {pair.Second.Bounds}."));

    [Fact]
    public Task LongestDouble_AtTheDefaultWidth_IsNotCut() => RunAsync(window =>
        Assert.False(IsLongestDoubleCut(window)));

    [Fact]
    public Task LongestDouble_AtTheMinimumWidth_ShowsAnEllipsis() => RunAsync(window =>
    {
        window.SidePanels.Restore(null, 160);
        Dispatcher.UIThread.RunJobs();

        Assert.True(IsLongestDoubleCut(window));
    });

    [Fact]
    public Task UnreadableCharacter_IsShownAsADash() => RunAsync(window =>
    {
        var texts = window.InspectorPane.GetVisualDescendants().OfType<TextBlock>()
            .Where(text => text.DataContext is InspectorRow { Label: "UTF-8" })
            .Select(text => text.Text);

        Assert.Equal(["UTF-8", "—"], texts);
    });

    [Fact]
    public Task ClickingARow_WithACutValue_CopiesTheWholeValue() => RunAsync(window =>
    {
        window.SidePanels.Restore(null, 160);
        Dispatcher.UIThread.RunJobs();

        Click(window, RowOf(window, "Double"));

        Assert.Equal(LongestDouble, _clipboard.Text);
    });

    [Fact]
    public Task ClickingARow_WithoutAValue_CopiesNothing() => RunAsync(window =>
    {
        var row = RowOf(window, "UTF-8");

        Click(window, row);

        Assert.Null(_clipboard.Text);
        Assert.False(row.IsEffectivelyEnabled);
    });

    [Fact]
    public Task ClickingARow_KeepsFocusInTheEditor() => RunAsync(window =>
    {
        window.HexView.Focus();
        var lostFocus = false;
        window.HexView.LostFocus += (_, _) => lostFocus = true;

        Click(window, RowOf(window, "UInt8"));

        Assert.Equal("255", _clipboard.Text);
        Assert.Same(window.HexView, FocusedElement(window));
        Assert.False(lostFocus);
    });

    [Fact]
    public Task ClickingARow_AfterTheFirstDigit_LetsTheNextDigitCompleteTheByte() => RunAsync((window, vm) =>
    {
        window.HexView.Focus();
        window.KeyTextInput("A");

        Click(window, RowOf(window, "UInt8"));
        window.KeyTextInput("B");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("175", _clipboard.Text);
        Assert.Equal(0xAB, vm.Document!.Buffer.ReadByte(0));
        Assert.Equal(0xFF, vm.Document.Buffer.ReadByte(1));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Tab_FromTheByteOrder_VisitsOnlyTheReadableRows() => RunAsync((window, vm) =>
    {
        var readable = vm.InspectorRows.Where(row => row.Value is not null).Select(row => row.Label).ToList();
        Assert.Equal(["Double", "UTF-16"], readable[^2..]);
        var bigEndian = window.InspectorPane.GetVisualDescendants().OfType<ToggleButton>()
            .Single(button => button.Content is "BE");
        Assert.True(bigEndian.Focus(NavigationMethod.Tab));

        var visited = new List<string?>();
        for (var i = 0; i <= readable.Count; i++)
        {
            Press(window, Key.Tab, PhysicalKey.Tab);
            visited.Add(((FocusedElement(window) as Button)?.DataContext as InspectorRow)?.Label);
        }

        Assert.Equal([.. readable, null], visited);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(Key.Enter, PhysicalKey.Enter)]
    [InlineData(Key.Space, PhysicalKey.Space)]
    public Task Key_OnAFocusedRow_CopiesTheValue(Key key, PhysicalKey physicalKey) => RunAsync(window =>
    {
        Assert.True(RowOf(window, "Int8").Focus(NavigationMethod.Tab));

        Press(window, key, physicalKey);

        Assert.Equal("-1", _clipboard.Text);
    });

    [Fact]
    public Task PointingAtARow_ShowsOnlyItsCopyIcon() => RunAsync(window =>
    {
        window.MouseMove(CenterOf(window, RowOf(window, "UInt8")));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, CopyIconOpacity(RowOf(window, "UInt8")));
        Assert.Equal(0, CopyIconOpacity(RowOf(window, "Int8")));
    });

    [Fact]
    public Task FocusingARow_WithTheKeyboard_ShowsItsCopyIcon() => RunAsync(window =>
    {
        var row = RowOf(window, "Int8");
        Assert.Equal(0, CopyIconOpacity(row));

        Assert.True(row.Focus(NavigationMethod.Tab));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, CopyIconOpacity(row));
    });

    [Theory]
    [InlineData(false, ":pointerover", "#0FFFFFFF")]
    [InlineData(false, ":pressed", "#0AFFFFFF")]
    [InlineData(true, ":pointerover", "#00FFFFFF")]
    [InlineData(true, ":pressed", "#1FFFFFFF")]
    public Task Rows_FollowTheHoverColorsOfThePlatform(bool isMacOS, string state, string expected) => RunAsync(window =>
    {
        var row = RowOf(window, "UInt8");

        ((IPseudoClasses)row.Classes).Set(state, true);
        Dispatcher.UIThread.RunJobs();

        var background = row.GetVisualDescendants().OfType<ContentPresenter>().First().Background;
        Assert.Equal(Color.Parse(expected), Assert.IsAssignableFrom<ISolidColorBrush>(background).Color);
    }, isMacOS);

    [Fact]
    public Task RowToolTip_WithACutValue_ShowsTheWholeValue() => RunAsync(window =>
    {
        window.SidePanels.Restore(null, 160);
        Dispatcher.UIThread.RunJobs();
        var row = RowOf(window, "Double");

        ToolTip.SetIsOpen(row, true);

        Assert.True(ToolTip.GetIsOpen(row));
        Assert.Equal(LongestDouble, ToolTip.GetTip(row));
        ToolTip.SetIsOpen(row, false);
    });

    [Fact]
    public Task RowToolTip_WithoutACutValue_DoesNotOpen() => RunAsync(window =>
    {
        var row = RowOf(window, "Double");
        Assert.NotNull(ToolTip.GetTip(row));

        ToolTip.SetIsOpen(row, true);

        Assert.False(ToolTip.GetIsOpen(row));
    });

    [Fact]
    public Task ClickingARow_WhileSaving_ShowsTheResultBesideTheProgress() => RunWhileSavingAsync((window, vm) =>
    {
        Click(window, RowOf(window, "UInt8"));

        var items = StatusBarItems(window);
        AssertNoOverlap(items);
        var texts = items.OfType<TextBlock>().ToList();
        Assert.Equal([vm.StatusBarPositionText, "クリップボードにコピーしました", vm.SaveProgressText],
            texts.Take(3).Select(text => text.Text));
        Assert.All(texts, text =>
        {
            Assert.False(text.TextLayout.TextLines[0].HasCollapsed);
            Assert.True(text.TextLayout.WidthIncludingTrailingWhitespace <= text.Bounds.Width, $"{text.Text} is cut.");
        });
    });

    [Theory]
    [InlineData("ja")]
    [InlineData("en-US")]
    public Task FailedCopy_InANarrowWindow_LeavesTheItemsOnTheRightInPlace(string culture) => RunWhileSavingAsync((window, vm) =>
    {
        Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo(culture));
        try
        {
            window.Width = 544;
            Dispatcher.UIThread.RunJobs();
            var itemsOnTheRight = StatusBarItems(window)[1..];
            var bounds = itemsOnTheRight.Select(item => item.Bounds).ToList();
            _clipboard.SetTextResults.Enqueue(Task.FromException(new COMException("OpenClipboard failed.")));

            Click(window, RowOf(window, "UInt8"));

            Assert.Equal(Strings.ClipboardCopyFailed, vm.ClipboardStatusText);
            var items = StatusBarItems(window);
            Assert.Contains(items, item => item is TextBlock { Text: var text } && text == vm.ClipboardStatusText);
            Assert.Equal(bounds, itemsOnTheRight.Select(item => item.Bounds));
            AssertNoOverlap(items);
        }
        finally
        {
            Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo("ja"));
        }
    });
}
