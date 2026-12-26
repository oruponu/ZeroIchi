using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using ZeroIchi.Controls;
using ZeroIchi.Models.Text;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlModifiedUnderlineTests : IDisposable
{
    static HexViewControlModifiedUnderlineTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private const long OtherRow = 0x30;

    private static readonly Color ModifiedColor = Color.Parse("#FF994F");
    private static readonly Color CursorColor = Color.Parse("#264F78");
    private static readonly Color SelectionColor = Color.Parse("#66264F78");

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public HexViewControlModifiedUnderlineTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private readonly record struct Fill(Color Color, Rect Bounds);

    private readonly record struct Cell(Rect Hex, Rect Text);

    private sealed class Editor(MainWindowViewModel vm, HexViewControl view)
    {
        public void Edit(long offset) => vm.OnByteModified(offset, (byte)'b', OtherRow);

        public void Select(long cursor, long start = 0, long length = 0)
        {
            vm.CursorPosition = cursor;
            vm.SelectionStart = start;
            vm.SelectionLength = length;
        }

        public DrawingGroup Draw()
        {
            var drawing = new DrawingGroup();
            using (var context = drawing.Open())
                view.Render(context);
            return drawing;
        }

        public List<Fill> Fills() =>
            [.. Groups(Draw()).SelectMany(g => g.Children).OfType<GeometryDrawing>()
                .Where(d => d.Brush is ISolidColorBrush)
                .Select(d => new Fill(((ISolidColorBrush)d.Brush!).Color, d.Geometry!.Bounds))];

        public Rect[] Underlines() =>
            [.. Fills().Where(f => f.Color == ModifiedColor).Select(f => f.Bounds).OrderBy(r => r.Y).ThenBy(r => r.X)];

        public Cell CellAt(long offset)
        {
            Select(offset);
            var fills = Fills();
            Select(OtherRow);
            var text = Assert.Single(fills, f => f.Color == SelectionColor).Bounds;
            var hex = Assert.Single(fills, f => f.Color == CursorColor && f.Bounds.Y == text.Y && f.Bounds.X > 0).Bounds;
            return new Cell(hex, text);
        }
    }

    private Task RunAsync(TextColumnEncoding encoding, Action<Editor> test) => HeadlessTestApp.RunAsync(async () =>
    {
        var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, [.. Enumerable.Repeat((byte)'a', 0x40)]);
        var vm = CreateViewModel();
        await vm.OpenFileAsync(path);
        await vm.SetTextEncodingCommand.ExecuteAsync(encoding);
        var window = new MainWindow { DataContext = vm, Width = 1000, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var editor = new Editor(vm, window.HexView);
            editor.Select(OtherRow);
            test(editor);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
            window.Close();
        }
    });

    private Task RunAsync(Action<Editor> test) => RunAsync(TextColumnEncoding.Ascii, test);

    private static IEnumerable<DrawingGroup> Groups(DrawingGroup group) =>
        group.Children.OfType<DrawingGroup>().SelectMany(Groups).Prepend(group);

    private static bool IsUnderline(Drawing drawing) =>
        drawing is GeometryDrawing { Brush: ISolidColorBrush brush } && brush.Color == ModifiedColor;

    private static Rect Below(Rect first, Rect last) =>
        new(first.X + 2, first.Bottom - 3, last.Right - first.X - 4, 2);

    private static void AssertRects(Rect[] expected, Rect[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        foreach (var (e, a) in expected.Zip(actual))
        {
            Assert.Equal(e.X, a.X, 0.01);
            Assert.Equal(e.Y, a.Y, 0.01);
            Assert.Equal(e.Width, a.Width, 0.01);
            Assert.Equal(e.Height, a.Height, 0.01);
        }
    }

    [Theory]
    [InlineData(TextColumnEncoding.Ascii)]
    [InlineData(TextColumnEncoding.Utf8)]
    public Task ModifiedByte_IsUnderlinedInBothColumns(TextColumnEncoding encoding) => RunAsync(encoding, editor =>
    {
        var cell = editor.CellAt(0x12);

        editor.Edit(0x12);

        AssertRects([Below(cell.Hex, cell.Hex), Below(cell.Text, cell.Text)], editor.Underlines());
    });

    [Fact]
    public Task AdjacentModifiedBytes_ShareAnUnderline() => RunAsync(editor =>
    {
        var first = editor.CellAt(0x12);
        var last = editor.CellAt(0x13);

        editor.Edit(0x12);
        editor.Edit(0x13);

        AssertRects([Below(first.Hex, last.Hex), Below(first.Text, last.Text)], editor.Underlines());
    });

    [Fact]
    public Task SeparateModifiedBytes_HaveTheirOwnUnderlines() => RunAsync(editor =>
    {
        var first = editor.CellAt(0x12);
        var last = editor.CellAt(0x14);

        editor.Edit(0x12);
        editor.Edit(0x14);

        AssertRects(
            [Below(first.Hex, first.Hex), Below(last.Hex, last.Hex), Below(first.Text, first.Text), Below(last.Text, last.Text)],
            editor.Underlines());
    });

    [Fact]
    public Task ModifiedBytesAroundTheMiddleOfTheRow_AreSplitOnlyInTheHexColumn() => RunAsync(editor =>
    {
        var first = editor.CellAt(0x17);
        var last = editor.CellAt(0x18);

        editor.Edit(0x17);
        editor.Edit(0x18);

        AssertRects(
            [Below(first.Hex, first.Hex), Below(last.Hex, last.Hex), Below(first.Text, last.Text)],
            editor.Underlines());
    });

    [Fact]
    public Task ModifiedBytesAcrossRows_AreUnderlinedOnEachRow() => RunAsync(editor =>
    {
        var first = editor.CellAt(0x1F);
        var last = editor.CellAt(0x20);

        editor.Edit(0x1F);
        editor.Edit(0x20);

        AssertRects(
            [Below(first.Hex, first.Hex), Below(first.Text, first.Text), Below(last.Hex, last.Hex), Below(last.Text, last.Text)],
            editor.Underlines());
    });

    [Theory]
    [InlineData(0x12, 0, 0)]
    [InlineData(0x14, 0x11, 4)]
    public Task Underline_IsDrawnOverTheCursorAndTheSelection(long cursor, long start, long length) => RunAsync(editor =>
    {
        editor.Edit(0x12);
        editor.Select(cursor, start, length);

        var fills = editor.Fills();

        var underlines = fills.Where(f => f.Color == ModifiedColor).ToArray();
        Assert.Equal(2, underlines.Length);
        foreach (var underline in underlines)
        {
            var index = fills.IndexOf(underline);
            Assert.Contains(fills.Take(index),
                f => (f.Color == CursorColor || f.Color == SelectionColor) && f.Bounds.Contains(underline.Bounds));
            Assert.DoesNotContain(fills.Skip(index + 1), f => f.Bounds.Intersects(underline.Bounds));
        }
    });

    [Theory]
    [InlineData(TextColumnEncoding.Ascii)]
    [InlineData(TextColumnEncoding.Utf8)]
    public Task Underline_IsDrawnAfterTheText(TextColumnEncoding encoding) => RunAsync(encoding, editor =>
    {
        editor.Edit(0x3F);

        var rows = Assert.Single(Groups(editor.Draw()), g => g.Children.Any(IsUnderline)).Children;

        Assert.Contains(rows, d => d is GlyphRunDrawing);
        Assert.All(rows.TakeLast(2), d => Assert.True(IsUnderline(d)));
    });

    [Fact]
    public Task ModifyingAByte_AddsNothingButTheUnderlines() => RunAsync(editor =>
    {
        var before = editor.Fills();

        editor.Edit(0x12);

        var after = editor.Fills();
        Assert.Contains(after, f => f.Color == ModifiedColor);
        Assert.Equal(before, after.Where(f => f.Color != ModifiedColor));
    });
}
