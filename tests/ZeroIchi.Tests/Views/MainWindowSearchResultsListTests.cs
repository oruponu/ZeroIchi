using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Themes.Fluent;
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

    static MainWindowSearchResultsListTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public MainWindowSearchResultsListTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private Task RunAsync(Func<MainWindowViewModel, MainWindow, Task> test, bool isListOpen = true) =>
        HeadlessTestApp.RunAsync(async () =>
        {
            var path = Path.Combine(_tempDir, "a.bin");
            File.WriteAllBytes(path, CreateBytes());
            var vm = CreateViewModel();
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
                await vm.DisposeDocumentAsync();
                await HeadlessTestApp.CloseAsync(window);
                Application.Current!.Styles.Remove(theme);
            }
        });

    private static byte[] CreateBytes()
    {
        var bytes = new byte[FileSize];
        for (var offset = 0; offset < FileSize; offset += MatchInterval) bytes[offset] = 0xAB;
        return bytes;
    }

    private static async Task SearchAsync(MainWindowViewModel vm)
    {
        vm.SearchText = "AB";
        await vm.SearchUpdate;
        RunLayout();
    }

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
