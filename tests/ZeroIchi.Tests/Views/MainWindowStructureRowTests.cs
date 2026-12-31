using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using ZeroIchi.Controls;
using ZeroIchi.Localization;
using ZeroIchi.Tests.ViewModels;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowStructureRowTests : IDisposable
{
    static MainWindowStructureRowTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private const string LongName = "a_rather_long_field_name";

    private const string Yaml = $"""
        meta:
          id: zi
        seq:
          - id: magic
            contents: ZI
          - id: outer
            type: outer
        types:
          outer:
            seq:
              - id: middle
                type: middle
          middle:
            seq:
              - id: inner
                type: inner
          inner:
            seq:
              - id: {LongName}
                size: 3
        """;

    private const string DeepYaml = """
        meta:
          id: zi
        seq:
          - id: magic
            contents: ZI
          - id: top
            type: level(1)
        types:
          level:
            params:
              - id: n
                type: u1
            seq:
              - id: value
                type: u1
              - id: next
                type: level(n + 1)
                if: n < 12
        """;

    private static readonly byte[] Whole = "ZI\u0001\u0002\u0003"u8.ToArray();
    private static readonly byte[] Truncated = "ZI\u0001"u8.ToArray();

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public MainWindowStructureRowTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private Task RunAsync(bool isMacOS, byte[] data, Action<MainWindowViewModel, MainWindow> test, string yaml = Yaml) => HeadlessTestApp.RunAsync(async () =>
    {
        var path = Path.Combine(_tempDir, "a.bin");
        File.WriteAllBytes(path, data);
        var vm = MainWindowViewModelStructureUpdateTests.Create(
            MainWindowViewModelStructureUpdateTests.Registry(null, yaml), TimeSpan.Zero);
        await vm.OpenFileAsync(path);
        await vm.StructureUpdate;
        var theme = new FluentTheme();
        Application.Current!.Styles.Add(theme);
        var window = new MainWindow(isMacOS) { DataContext = vm, Width = 900, Height = 400 };
        try
        {
            window.Show();
            HeadlessTestApp.RunLayout();
            test(vm, window);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
            await HeadlessTestApp.CloseAsync(window);
            Application.Current!.Styles.Remove(theme);
        }
    });

    private static ListBoxItem Row(MainWindow window, string name) =>
        window.StructureTreeList.GetVisualDescendants().OfType<ListBoxItem>()
            .Single(i => i.DataContext is StructureTreeItem item && item.Name == name);

    private static TextBlock[] Texts(MainWindow window, string name) =>
        [.. Row(window, name).GetVisualDescendants().OfType<StructureRowPanel>().Single().Children.Cast<TextBlock>()];

    private static double Right(Visual visual, MainWindow window) =>
        visual.TranslatePoint(new Point(visual.Bounds.Width, 0), window)!.Value.X;

    private static bool IsCut(TextBlock text) => text.TextLayout.TextLines[0].HasCollapsed;

    private static void ShrinkToTheMinimum(MainWindow window)
    {
        window.PanelGrid.ColumnDefinitions[0].Width = new GridLength(160);
        HeadlessTestApp.RunLayout();
        Assert.Equal(160, window.StructurePane.Bounds.Width);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Values_AlignToTheRightEdge(bool isMacOS) => RunAsync(isMacOS, Whole, (_, window) =>
    {
        var magic = Texts(window, "magic")[2];
        var leaf = Texts(window, LongName)[2];

        Assert.Equal(("ZI", "01 02 03"), (magic.Text, leaf.Text));
        Assert.Equal(Right(magic, window), Right(leaf, window), 0.01);
        var pane = Right(window.StructurePane, window);
        Assert.InRange(Right(leaf, window), pane - 16, pane);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task LongTexts_AreTrimmedAtTheMinimumWidth(bool isMacOS) => RunAsync(isMacOS, Whole, (_, window) =>
    {
        ShrinkToTheMinimum(window);

        var texts = Texts(window, LongName);
        Assert.All([texts[0], texts[2]], text => Assert.True(IsCut(text) && text.Bounds.Width > 0, text.Text));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TheIncompleteMark_IsNotCutAtTheMinimumWidth(bool isMacOS) => RunAsync(isMacOS, Truncated, (_, window) =>
    {
        ShrinkToTheMinimum(window);

        var mark = Texts(window, LongName)[3];
        Assert.Equal("(未完了)", mark.Text);
        Assert.False(IsCut(mark));
        Assert.True(mark.Bounds.Width >= mark.TextLayout.WidthIncludingTrailingWhitespace);
        Assert.True(Right(mark, window) <= Right(window.StructurePane, window));
    });

    [Theory]
    [InlineData(false, "#808080")]
    [InlineData(true, "#B3FFFFFF")]
    public Task GrayTexts_AreReadableOnTheFocusedSelection(bool isMacOS, string color) => RunAsync(isMacOS, Whole, (vm, window) =>
    {
        vm.SelectedStructureItem = vm.StructureTreeItems.Single(i => i.Name == "outer");
        Row(window, "outer").Focus();
        HeadlessTestApp.RunLayout();

        Assert.Equal(Color.Parse(color), ColorOf(Texts(window, "outer")[1]));
        Assert.Equal(Color.Parse(color), ColorOf(Texts(window, "outer")[2]));
        Assert.Equal(Color.Parse("#808080"), ColorOf(Texts(window, "middle")[2]));
        Assert.Equal(Color.Parse("#CE9178"), ColorOf(Texts(window, "magic")[2]));
    });

    private static Color ColorOf(TextBlock text) => Assert.IsAssignableFrom<ISolidColorBrush>(text.Foreground).Color;

    [Fact]
    public Task Texts_ShareTheBaseline() => RunAsync(isMacOS: false, Truncated, (_, window) =>
    {
        var baselines = Texts(window, LongName).Where(t => t.IsVisible)
            .Select(t => t.TranslatePoint(new Point(0, t.TextLayout.Baseline), window)!.Value.Y).ToList();

        Assert.Equal(3, baselines.Count);
        Assert.All(baselines, y => Assert.Equal(baselines[0], y, 0.5));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Rows_KeepTheirHeight(bool isMacOS) => RunAsync(isMacOS, Whole, (_, window) =>
        Assert.Equal([16, 20, 16], new[] { "magic", "outer", LongName }.Select(name => Row(window, name).Bounds.Height)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task List_DoesNotScrollHorizontally(bool isMacOS) => RunAsync(isMacOS, Truncated, (_, window) =>
    {
        ShrinkToTheMinimum(window);

        var scroll = window.StructureTreeList.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.Equal(ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);
        Assert.True(scroll.Extent.Width <= scroll.Viewport.Width, $"{scroll.Extent} {scroll.Viewport}");
    });

    [Fact]
    public Task ChangingTheLanguage_UpdatesTheRows() => RunAsync(isMacOS: false, Truncated, (_, window) =>
    {
        try
        {
            Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo("en-US"));
            HeadlessTestApp.RunLayout();

            var texts = Texts(window, LongName);
            Assert.StartsWith("Not enough data", texts[2].Text);
            Assert.Equal("(incomplete)", texts[3].Text);
            var row = texts[0].GetVisualAncestors().OfType<Control>().First(c => ToolTip.GetTip(c) is not null);
            Assert.Contains("Offset 0x00000002", Assert.IsType<string>(ToolTip.GetTip(row)));
        }
        finally
        {
            Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo("ja"));
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task DeepRows_KeepTheirTexts(bool isMacOS) => RunAsync(isMacOS, [.. "ZI"u8, .. new byte[12]], (vm, window) =>
    {
        var deepest = vm.StructureTreeItems.MaxBy(i => i.Depth)!;
        Assert.Equal((12, "value"), (deepest.Depth, deepest.Name));
        window.StructureTreeList.ScrollIntoView(deepest);
        HeadlessTestApp.RunLayout();

        var row = window.StructureTreeList.ContainerFromItem(deepest)!;
        var texts = row.GetVisualDescendants().OfType<StructureRowPanel>().Single().Children.Cast<TextBlock>().ToList();
        Assert.All([texts[0], texts[2]], text => Assert.False(IsCut(text) || text.Bounds.Width == 0, $"{text.Text} {text.Bounds}"));
    }, DeepYaml);
}
