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

public abstract class HexViewDrawingTest : IDisposable
{
    static HexViewDrawingTest() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    protected const long OtherRow = 0x30;

    protected static readonly Color CursorColor = Color.Parse("#264F78");
    protected static readonly Color SelectionColor = Color.Parse("#66264F78");

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    protected HexViewDrawingTest() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        Directory.Delete(_tempDir, recursive: true);
        GC.SuppressFinalize(this);
    }

    protected readonly record struct Fill(Color Color, Rect Bounds);

    protected readonly record struct Cell(Rect Hex, Rect Text);

    protected sealed class Editor(MainWindowViewModel vm, HexViewControl view)
    {
        public void Edit(long offset) => vm.OnByteModified(offset, (byte)'b', OtherRow);

        public void Select(long cursor, long start = 0, long length = 0)
        {
            vm.CursorPosition = cursor;
            vm.SelectionStart = start;
            vm.SelectionLength = length;
        }

        public void SetMatches(int length, long current, params long[] offsets)
        {
            vm.SearchMatchLength = length;
            vm.SearchMatchOffsets = offsets;
            vm.CurrentSearchMatchOffset = current;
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

        public Rect[] RectsOf(Color color) =>
            [.. Fills().Where(f => f.Color == color).Select(f => f.Bounds).OrderBy(r => r.Y).ThenBy(r => r.X)];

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

    protected Task RunAsync(TextColumnEncoding encoding, Action<Editor> test, byte[]? content = null) =>
        HeadlessTestApp.RunAsync(async () =>
        {
            var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".bin");
            File.WriteAllBytes(path, content ?? [.. Enumerable.Repeat((byte)'a', 0x40)]);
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

    protected Task RunAsync(Action<Editor> test) => RunAsync(TextColumnEncoding.Ascii, test);

    protected static IEnumerable<DrawingGroup> Groups(DrawingGroup group) =>
        group.Children.OfType<DrawingGroup>().SelectMany(Groups).Prepend(group);

    protected static void AssertRects(Rect[] expected, Rect[] actual)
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
}
