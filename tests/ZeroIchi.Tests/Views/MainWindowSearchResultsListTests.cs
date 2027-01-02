using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZeroIchi.Localization;
using ZeroIchi.Models.Text;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.HeadlessTestApp;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowSearchResultsListTests : IDisposable
{
    private const int FileSize = 0x40000;
    private const int MatchInterval = 0x1000;

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));
    private readonly List<GatedByteBuffer> _gates = [];

    static MainWindowSearchResultsListTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public MainWindowSearchResultsListTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private Task RunAsync(Func<MainWindowViewModel, MainWindow, Task> test, bool isGated = false, int firstMatch = 0,
        bool isListOpen = true) =>
        HeadlessTestApp.RunAsync(async () =>
        {
            var path = Path.Combine(_tempDir, "a.bin");
            File.WriteAllBytes(path, CreateBytes(firstMatch));
            var vm = CreateViewModel();
            vm.SearchFlushInterval = TimeSpan.FromMilliseconds(10);
            vm.SearchSource = snapshot =>
            {
                var gate = new GatedByteBuffer(snapshot);
                if (!isGated) gate.OpenAll();
                _gates.Add(gate);
                return gate;
            };
            await vm.OpenFileAsync(path);
            var theme = new FluentTheme();
            Application.Current!.Styles.Add(theme);
            var window = new MainWindow(isMacOS: false) { DataContext = vm, Width = 1280, Height = 720 };
            window.Show();
            vm.IsSearchResultsOpen = isListOpen;
            vm.OpenSearchCommand.Execute(null);
            RunLayout();
            try
            {
                await test(vm, window);
            }
            finally
            {
                foreach (var gate in _gates) gate.OpenAll();
                await vm.SearchUpdate;
                await vm.DisposeDocumentAsync();
                await HeadlessTestApp.CloseAsync(window);
                Application.Current!.Styles.Remove(theme);
            }
        });

    private static byte[] CreateBytes(int firstMatch)
    {
        var bytes = new byte[FileSize];
        for (var offset = firstMatch; offset < FileSize; offset += MatchInterval) bytes[offset] = 0xAB;
        return bytes;
    }

    private static async Task SearchAsync(MainWindowViewModel vm)
    {
        vm.SearchText = "AB";
        await vm.SearchUpdate;
        RunLayout();
    }

    private async Task ScanChunkAsync(MainWindowViewModel vm, int expectedMatches)
    {
        _gates[0].Allow(1);
        await WaitUntilAsync(() => vm.SearchResults.Count == expectedMatches);
        RunLayout();
    }

    private static long[] WithRowsAbove(MainWindowViewModel vm, int count) =>
        [.. Enumerable.Range(0, count).Select(i => (long)i * MatchInterval), .. vm.SearchMatchOffsets];

    private static void Scroll(MainWindow window, double y)
    {
        window.SearchResultsList.Scroll!.Offset = new Vector(0, y);
        RunLayout();
    }

    private static IEnumerable<(SearchResult Result, double Y)> VisibleRows(MainWindow window)
    {
        var viewer = window.SearchResultsList.GetVisualDescendants().OfType<ScrollViewer>().First();
        return viewer.GetVisualDescendants().OfType<ListBoxItem>()
            .Where(row => row.IsEffectivelyVisible && row.DataContext is SearchResult)
            .Select(row => ((SearchResult)row.DataContext!, row.TranslatePoint(default, viewer)!.Value.Y))
            .Where(row => row.Y > -22 && row.Y < viewer.Viewport.Height)
            .OrderBy(row => row.Y);
    }

    private static (string Address, double Y) FirstRow(MainWindow window)
    {
        var (result, y) = VisibleRows(window).First();
        return (result.Address, y);
    }

    private static void AssertFullyVisible(MainWindow window, long offset)
    {
        var height = window.SearchResultsList.Scroll!.Viewport.Height;
        Assert.Contains(VisibleRows(window), row => row.Result.Offset == offset && row.Y >= 0 && row.Y + 22 <= height);
    }

    private static Point RowCenter(MainWindow window, long offset)
    {
        var row = window.SearchResultsList.GetVisualDescendants().OfType<ListBoxItem>()
            .Single(item => item.DataContext is SearchResult result && result.Offset == offset);
        return row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
    }

    private static void Click(MainWindow window, Point point, MouseButton button = MouseButton.Left,
        RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.MouseDown(point, button, modifiers);
        window.MouseUp(point, button, modifiers);
        RunLayout();
    }

    private static object? FocusedElement(MainWindow window) => window.FocusManager?.GetFocusedElement();

    [Fact]
    public Task CurrentMatch_IsSelectedAndVisible() => RunAsync(async (vm, window) =>
    {
        await SearchAsync(vm);
        Assert.Equal(0, window.SearchResultsList.SelectedIndex);

        vm.FindPreviousCommand.Execute(null);
        RunLayout();

        Assert.Equal(63, window.SearchResultsList.SelectedIndex);
        AssertFullyVisible(window, 0x3F000);
    });

    [Fact]
    public Task ClickingARow_MovesToTheMatchAndFocusesTheEditor() => RunAsync(async (vm, window) =>
    {
        await SearchAsync(vm);
        window.SearchTextBox.Focus();

        Click(window, RowCenter(window, 0x3000));

        Assert.Equal(0x3000, vm.CursorPosition);
        Assert.Equal(1, vm.SelectionLength);
        Assert.Equal("4/64", vm.SearchStatusText);
        Assert.Same(window.HexView, FocusedElement(window));
    });

    [Theory]
    [InlineData("double")]
    [InlineData("right")]
    [InlineData("drag")]
    [InlineData("ctrl")]
    public Task ClickingInOtherWays_MovesToTheMatchAndFocusesTheEditor(string way) => RunAsync(async (vm, window) =>
    {
        await SearchAsync(vm);
        window.SearchTextBox.Focus();
        var row = RowCenter(window, 0x3000);

        switch (way)
        {
            case "double":
                Click(window, row);
                Click(window, row);
                break;
            case "right":
                Click(window, row, MouseButton.Right);
                break;
            case "drag":
                window.MouseDown(row, MouseButton.Left);
                window.MouseMove(row + new Point(0, 22));
                window.MouseUp(row + new Point(0, 22), MouseButton.Left);
                RunLayout();
                break;
            case "ctrl":
                vm.SelectSearchMatch(3);
                RunLayout();
                vm.CursorPosition = 0;
                Click(window, row, modifiers: RawInputModifiers.Control);
                break;
        }

        Assert.Equal(0x3000, vm.CursorPosition);
        Assert.Equal(3, window.SearchResultsList.SelectedIndex);
        Assert.Same(window.HexView, FocusedElement(window));
    });

    [Fact]
    public Task ClickingTheSelectedRowAgain_ReturnsToTheMatch() => RunAsync(async (vm, window) =>
    {
        await SearchAsync(vm);
        var row = RowCenter(window, 0x3000);
        Click(window, row);
        Click(window, window.HexView.TranslatePoint(new Point(120, 60), window)!.Value);
        Assert.NotEqual(0x3000, vm.CursorPosition);

        Click(window, row);

        Assert.Equal(0x3000, vm.CursorPosition);
    });

    [Fact]
    public Task ClickingTheSelectedRowAgain_ScrollsTheEditorBack() => RunAsync(async (vm, window) =>
    {
        await SearchAsync(vm);
        var row = RowCenter(window, 0x3000);
        Click(window, row);
        IScrollable editor = window.HexView;
        editor.Offset = new Vector(0, editor.Extent.Height);
        RunLayout();
        Assert.False(window.HexView.IsCursorRowVisible);
        await Task.Delay(Application.Current!.PlatformSettings!.GetDoubleTapTime(PointerType.Mouse) + TimeSpan.FromMilliseconds(50));

        Click(window, row);

        Assert.True(window.HexView.IsCursorRowVisible);
    });

    [Theory]
    [InlineData(true, "AB 00", true)]
    [InlineData(true, "AB 00", false)]
    [InlineData(false, "hello", true)]
    [InlineData(false, "hello", false)]
    public Task TypingInTheSearchBox_KeepsTheFocusAndTheFile(bool isHex, string text, bool isListOpen) => RunAsync(async (vm, window) =>
    {
        byte[] bytes = [0xAB, 0, .. "hello world hello"u8, 0xAB, 0];
        var path = Path.Combine(_tempDir, "typing.bin");
        File.WriteAllBytes(path, bytes);
        await vm.OpenFileAsync(path);
        vm.IsHexSearch = isHex;
        window.SearchTextBox.Focus();

        foreach (var key in text)
        {
            window.KeyTextInput(key.ToString());
            await vm.SearchUpdate;
            RunLayout();
        }

        Assert.Same(window.SearchTextBox, FocusedElement(window));
        Assert.Equal(text, vm.SearchText);
        Assert.False(vm.Document!.IsModified);
        Assert.Equal(2, vm.SearchResults.Count);
    }, isListOpen: isListOpen);

    [Fact]
    public Task RightClickingTheSelectedRowAgain_ReturnsToTheMatch() => RunAsync(async (vm, window) =>
    {
        await SearchAsync(vm);
        var row = RowCenter(window, 0x3000);
        Click(window, row);
        vm.CursorPosition = 0;

        Click(window, row, MouseButton.Right);

        Assert.Equal(0x3000, vm.CursorPosition);
    });

    [Fact]
    public Task TappingARow_MovesToTheMatchAndFocusesTheEditor() => RunAsync(async (vm, window) =>
    {
        await SearchAsync(vm);
        var row = RowCenter(window, 0x3000);

        using (var touch = window.TouchBegin(row))
            window.TouchEnd(touch, row);
        RunLayout();

        Assert.Equal(0x3000, vm.CursorPosition);
        Assert.Equal(3, window.SearchResultsList.SelectedIndex);
        Assert.Same(window.HexView, FocusedElement(window));
    });

    [Fact]
    public Task SwipingTheList_DoesNotMoveToAMatch() => RunAsync(async (vm, window) =>
    {
        await SearchAsync(vm);
        var row = RowCenter(window, 0x3000);

        using (var touch = window.TouchBegin(row))
        {
            window.TouchMove(touch, row - new Point(0, 50));
            window.TouchEnd(touch, row - new Point(0, 50));
        }
        RunLayout();

        Assert.Equal(0, vm.CursorPosition);
        Assert.Equal(0, window.SearchResultsList.SelectedIndex);
    });

    [Fact]
    public Task ClickThenType_EditsTheMatchAndFindNextBringsTheListBack() => RunAsync(async (vm, window) =>
    {
        await SearchAsync(vm);
        Click(window, RowCenter(window, 0x3000));

        window.KeyTextInput("1");
        RunLayout();

        Assert.Equal(0x1B, vm.Document!.Buffer.ReadByte(0x3000));
        Assert.Empty(vm.SearchResults);
        Assert.Contains(window.SearchResultsPane.GetVisualDescendants().OfType<TextBlock>(),
            text => text.Text == Strings.SearchResultsCleared && text.IsEffectivelyVisible);
        Assert.Same(window.HexView, FocusedElement(window));

        vm.FindNextCommand.Execute(null);
        await vm.SearchUpdate;
        RunLayout();
        Assert.Equal(0x4000, vm.CursorPosition);
        Assert.Equal(63, vm.SearchResults.Count);
    });

    [Fact]
    public Task RowsInsertedAbove_DoNotMoveTheVisibleRows() => RunAsync(async (vm, window) =>
    {
        vm.CursorPosition = 0x20000;
        vm.SearchText = "AB";
        window.SearchTextBox.Focus();
        await ScanChunkAsync(vm, 16);
        await ScanChunkAsync(vm, 32);
        Scroll(window, 50);
        Assert.Equal(("00022000", -6), FirstRow(window));

        await ScanChunkAsync(vm, 48);
        Assert.Equal(402, window.SearchResultsList.Scroll!.Offset.Y);
        Assert.Equal(("00022000", -6), FirstRow(window));

        await ScanChunkAsync(vm, 64);
        Assert.Equal(754, window.SearchResultsList.Scroll!.Offset.Y);
        Assert.Equal(("00022000", -6), FirstRow(window));
        Assert.Same(window.SearchTextBox, FocusedElement(window));
    }, isGated: true);

    [Fact]
    public Task RowsInsertedTwiceBeforeLayout_DoNotMoveTheVisibleRows() => RunAsync(async (vm, window) =>
    {
        vm.CursorPosition = 0x20000;
        await SearchAsync(vm);
        Assert.Equal(32, vm.SearchResults.Count);
        Scroll(window, 50);

        vm.SearchResults.Extend(WithRowsAbove(vm, 16), 0x20000);
        vm.SearchResults.Extend(WithRowsAbove(vm, 32), 0x20000);
        RunLayout();

        Assert.Equal(754, window.SearchResultsList.Scroll!.Offset.Y);
        Assert.Equal(("00022000", -6), FirstRow(window));
    }, firstMatch: 0x20000);

    [Theory]
    [InlineData(1.25)]
    [InlineData(1.75)]
    public Task RowsInsertedAbove_AtAFractionalScale_DoNotMoveTheVisibleRows(double scaling) => RunAsync(async (vm, window) =>
    {
        window.SetRenderScaling(scaling);
        vm.CursorPosition = 0x20000;
        await SearchAsync(vm);
        Scroll(window, 40);
        var (address, y) = FirstRow(window);

        vm.SearchResults.Extend(WithRowsAbove(vm, 32), 0x20000);
        RunLayout();

        Assert.Equal(address, FirstRow(window).Address);
        Assert.Equal(y, FirstRow(window).Y, 0.01);
    }, firstMatch: 0x20000);

    [Fact]
    public Task RowsInsertedJustBelow_AtAFractionalScale_KeepTheScrollPosition() => RunAsync(async (vm, window) =>
    {
        window.SetRenderScaling(1.25);
        vm.CursorPosition = 0x20000;
        await SearchAsync(vm);
        long[] above = [.. Enumerable.Range(0, 100)];
        long[] below = vm.SearchMatchOffsets;
        vm.SearchResults.Extend([.. above, .. below], 0x20000);
        RunLayout();
        window.SearchResultsList.ScrollIntoView(99);
        RunLayout();
        Scroll(window, window.SearchResultsList.Scroll!.Offset.Y + VisibleRows(window).Single(row => row.Result.Offset == 99).Y);
        var before = FirstRow(window);
        Assert.Equal("00000063", before.Address);

        vm.SearchResults.Extend([.. above, .. Enumerable.Range(100, 10), .. below], 0x20000);
        RunLayout();

        Assert.Equal(before, FirstRow(window));
    }, firstMatch: 0x20000);

    [Fact]
    public Task RowsInsertedAbove_AreScrolledPastBeforeTheNextFrame() => RunAsync(async (vm, window) =>
    {
        vm.CursorPosition = 0x20000;
        await SearchAsync(vm);
        Scroll(window, 50);
        double? offsetOnRender = null;
        Dispatcher.UIThread.Post(() => offsetOnRender = window.SearchResultsList.Scroll!.Offset.Y, DispatcherPriority.Render);

        vm.SearchResults.Extend(WithRowsAbove(vm, 16), 0x20000);
        RunLayout();

        Assert.Equal(402, offsetOnRender);
    }, firstMatch: 0x20000);

    [Fact]
    public Task RowsInsertedBelow_KeepTheScrollPosition() => RunAsync(async (vm, window) =>
    {
        vm.CursorPosition = 0x20000;
        await SearchAsync(vm);
        vm.SearchResults.Extend(WithRowsAbove(vm, 16), 0x20000);
        RunLayout();
        Scroll(window, 50);

        vm.SearchResults.Extend(WithRowsAbove(vm, 32), 0x20000);
        RunLayout();

        Assert.Equal(50, window.SearchResultsList.Scroll!.Offset.Y);
        Assert.Equal(("00002000", -6), FirstRow(window));
    }, firstMatch: 0x20000);

    [Fact]
    public Task RowsAppendedBelow_KeepTheScrollPosition() => RunAsync(async (vm, window) =>
    {
        vm.CursorPosition = 0x20000;
        vm.SearchText = "AB";
        await ScanChunkAsync(vm, 16);
        Scroll(window, 50);

        await ScanChunkAsync(vm, 32);

        Assert.Equal(50, window.SearchResultsList.Scroll!.Offset.Y);
    }, isGated: true);

    [Fact]
    public Task OpeningTheList_ScrollsToTheCurrentMatch() => RunAsync(async (vm, window) =>
    {
        await SearchAsync(vm);
        vm.FindPreviousCommand.Execute(null);
        RunLayout();

        vm.IsSearchResultsOpen = true;
        RunLayout();
        AssertFullyVisible(window, 0x3F000);

        vm.IsSearchResultsOpen = false;
        RunLayout();
        vm.SelectSearchMatch(0);
        RunLayout();
        vm.IsSearchResultsOpen = true;
        RunLayout();
        AssertFullyVisible(window, 0);
    }, isListOpen: false);

    [Fact]
    public Task ChangingTheTextEncoding_KeepsTheSelectedRowAndTheScrollPosition() => RunAsync(async (vm, window) =>
    {
        await SearchAsync(vm);
        vm.SelectSearchMatch(3);
        RunLayout();
        Scroll(window, 400);

        await vm.SetTextEncodingCommand.ExecuteAsync(TextColumnEncoding.ShiftJis);
        RunLayout();

        Assert.Equal(3, window.SearchResultsList.SelectedIndex);
        Assert.Equal(400, window.SearchResultsList.Scroll!.Offset.Y);
        Assert.Equal(0x3000, vm.CursorPosition);
    });
}
