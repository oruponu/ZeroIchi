using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using ZeroIchi.Controls;
using ZeroIchi.Localization;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.HeadlessTestApp;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowSearchResultsPaneTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    static MainWindowSearchResultsPaneTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public MainWindowSearchResultsPaneTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private Task RunAsync(Func<MainWindowViewModel, MainWindow, Task> test) => HeadlessTestApp.RunAsync(async () =>
    {
        var path = Path.Combine(_tempDir, "a.bin");
        File.WriteAllBytes(path, new byte[0x10000]);
        var vm = CreateViewModel();
        await vm.OpenFileAsync(path);
        var theme = new FluentTheme();
        Application.Current!.Styles.Add(theme);
        var window = new MainWindow(isMacOS: false) { DataContext = vm, Width = 1280, Height = 720 };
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

    private Task RunAsync(Action<MainWindowViewModel, MainWindow> test) => RunAsync((vm, window) =>
    {
        test(vm, window);
        return Task.CompletedTask;
    });

    private static void OpenSearch(MainWindowViewModel vm)
    {
        vm.OpenSearchCommand.Execute(null);
        RunLayout();
    }

    private static void OpenList(MainWindowViewModel vm)
    {
        vm.IsSearchResultsOpen = true;
        OpenSearch(vm);
    }

    private static async Task SearchAsync(MainWindowViewModel vm, string text)
    {
        vm.SearchText = text;
        await vm.SearchUpdate;
        RunLayout();
    }

    private static (double Editor, double List) Heights(MainWindow window) =>
        (window.EditorPane.Bounds.Height, window.SearchResultsPane.IsVisible ? window.SearchResultsPane.Bounds.Height : 0);

    private static Point GripCenter(MainWindow window)
    {
        var grip = window.SearchResultsGrip;
        return grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), window)!.Value;
    }

    private static void Drag(MainWindow window, double distance)
    {
        var start = GripCenter(window);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(0, distance / 2));
        window.MouseMove(start + new Point(0, distance));
        window.MouseUp(start + new Point(0, distance), MouseButton.Left);
        RunLayout();
    }

    private static void ClickToggle(MainWindow window)
    {
        var toggle = window.SearchResultsToggle;
        var center = toggle.TranslatePoint(new Point(toggle.Bounds.Width / 2, toggle.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        RunLayout();
    }

    private static void Resize(MainWindow window, double height)
    {
        window.Height = height;
        RunLayout();
    }

    [Fact]
    public Task List_IsClosedAtFirst() => RunAsync((vm, window) =>
    {
        OpenSearch(vm);

        Assert.Equal(660, window.PanelGrid.Bounds.Height);
        Assert.Equal((660, 0), Heights(window));
        Assert.False(window.SearchResultsGrip.IsVisible);
    });

    [Fact]
    public Task OpeningTheList_ShowsItBelowTheEditor() => RunAsync((vm, window) =>
    {
        OpenList(vm);
        Assert.Equal((436, 218), Heights(window));

        vm.IsSearchResultsOpen = false;
        RunLayout();
        Assert.Equal((660, 0), Heights(window));
    });

    [Fact]
    public Task Toggle_ShowsAndHidesTheList() => RunAsync((vm, window) =>
    {
        OpenSearch(vm);

        ClickToggle(window);
        Assert.True(window.SearchResultsToggle.IsChecked);
        Assert.Equal((436, 218), Heights(window));

        ClickToggle(window);
        Assert.False(window.SearchResultsToggle.IsChecked);
        Assert.Equal((660, 0), Heights(window));
    });

    [Fact]
    public Task ClosingTheSearch_HidesTheList() => RunAsync((vm, window) =>
    {
        OpenList(vm);
        Drag(window, -60);
        Assert.Equal((376, 278), Heights(window));

        vm.CloseOverlayCommand.Execute(null);
        RunLayout();
        Assert.Equal((660, 0), Heights(window));

        OpenSearch(vm);
        Assert.Equal((376, 278), Heights(window));
    });

    [Fact]
    public Task Dragging_StopsAtTheMinimumHeights() => RunAsync((vm, window) =>
    {
        OpenList(vm);

        Drag(window, 2000);
        Assert.Equal((574, 80), Heights(window));

        Drag(window, -2000);
        Assert.Equal((120, 534), Heights(window));
    });

    [Fact]
    public Task ResizingTheWindow_KeepsTheRatio() => RunAsync((vm, window) =>
    {
        OpenList(vm);
        Drag(window, -60);

        Resize(window, 500);
        Assert.Equal(250, Heights(window).Editor, 1.0);
        Assert.Equal(184, Heights(window).List, 1.0);

        Resize(window, 720);
        Assert.Equal(376, Heights(window).Editor, 1.0);
        Assert.Equal(278, Heights(window).List, 1.0);
    });

    [Fact]
    public Task DoubleClickingTheGrip_ResetsTheHeights() => RunAsync((vm, window) =>
    {
        OpenList(vm);
        Drag(window, -60);

        var center = GripCenter(window);
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        window.MouseDown(center, MouseButton.Left);
        window.MouseMove(center + new Point(0, 2));
        window.MouseUp(center + new Point(0, 2), MouseButton.Left);
        RunLayout();

        Assert.Equal((436, 218), Heights(window));
    });

    [Fact]
    public Task EscapeWhileDragging_LeavesAUsableHeight() => RunAsync((vm, window) =>
    {
        OpenList(vm);
        Assert.Same(window.SearchTextBox, window.FocusManager?.GetFocusedElement());

        var start = GripCenter(window);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(0, -50));
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        RunLayout();
        window.MouseMove(start + new Point(0, -100));
        window.MouseUp(start + new Point(0, -100), MouseButton.Left);
        RunLayout();
        Assert.Equal((660, 0), Heights(window));

        OpenSearch(vm);
        Assert.Equal((386, 268), Heights(window));
    });

    [Fact]
    public Task HidingTheList_DoesNotStopAnotherDrag() => RunAsync((vm, window) =>
    {
        OpenList(vm);
        Drag(window, -60);

        var start = window.HexView.TranslatePoint(new Point(120, 60), window)!.Value;
        window.MouseDown(start, MouseButton.Left);
        vm.IsSearchResultsOpen = false;
        RunLayout();
        window.MouseMove(start + new Point(0, 100));
        window.MouseUp(start + new Point(0, 100), MouseButton.Left);

        Assert.True(vm.SelectionLength > 16, $"{vm.SelectionLength}");
    });

    [Fact]
    public Task Dragging_KeepsTheFocus() => RunAsync((vm, window) =>
    {
        OpenList(vm);
        window.SearchTextBox.Focus();

        Drag(window, -60);

        Assert.Same(window.SearchTextBox, window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task OpeningTheList_KeepsTheCursorRowVisible() => RunAsync((vm, window) =>
    {
        vm.CursorPosition = 0x5000;
        OpenSearch(vm);
        Assert.True(window.HexView.IsCursorRowVisible);

        vm.IsSearchResultsOpen = true;
        RunLayout();

        Assert.Equal((436, 218), Heights(window));
        Assert.True(window.HexView.IsCursorRowVisible);
    });

    [Fact]
    public Task OpeningTheSearch_WithTheListOn_KeepsTheCursorRowVisible() => RunAsync((vm, window) =>
    {
        OpenList(vm);
        vm.CloseOverlayCommand.Execute(null);
        RunLayout();
        vm.CursorPosition = 0x5000;
        RunLayout();
        Assert.True(window.HexView.IsCursorRowVisible);

        OpenSearch(vm);

        Assert.Equal((436, 218), Heights(window));
        Assert.True(window.HexView.IsCursorRowVisible);
    });

    [Fact]
    public Task Rows_HaveTheSameHeight() => RunAsync(async (vm, window) =>
    {
        OpenList(vm);
        await SearchAsync(vm, "00");

        var rows = window.SearchResultsList.GetVisualDescendants().OfType<ListBoxItem>().ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.Equal(22, row.Bounds.Height));
    });

    [Fact]
    public Task Rows_UseTheFontsOfTheEditor() => RunAsync(async (vm, window) =>
    {
        var names = TextColumnFonts.FallbackFamilyNames;
        TextColumnFonts.FallbackFamilyNames = ["Yu Gothic UI"];
        try
        {
            OpenList(vm);
            await SearchAsync(vm, "00");

            var texts = window.SearchResultsList.GetVisualDescendants().OfType<MatchTextBlock>().ToList();
            Assert.NotEmpty(texts);
            Assert.All(texts, text => Assert.Equal(["Roboto Mono", "Yu Gothic UI"], text.FontFamily.FamilyNames));
        }
        finally
        {
            TextColumnFonts.FallbackFamilyNames = names;
        }
    });

    [Fact]
    public Task List_TakesNoFocus() => RunAsync(async (vm, window) =>
    {
        OpenList(vm);
        await SearchAsync(vm, "00");

        Assert.NotEmpty(window.SearchResultsList.GetVisualDescendants().OfType<ListBoxItem>());
        Assert.DoesNotContain(window.SearchResultsPane.GetVisualDescendants().OfType<InputElement>(),
            element => element.Focusable);
    });

    [Fact]
    public Task EmptyList_ShowsTheMessage() => RunAsync(async (vm, window) =>
    {
        OpenList(vm);
        await SearchAsync(vm, "AB");

        Assert.Contains(window.SearchResultsPane.GetVisualDescendants().OfType<TextBlock>(),
            text => text.Text == Strings.SearchResultsNone && text.IsEffectivelyVisible);
    });
}
