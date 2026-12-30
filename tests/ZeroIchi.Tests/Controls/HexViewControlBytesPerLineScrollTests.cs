using System.Text;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Themes.Fluent;
using ZeroIchi.Controls;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.HeadlessTestApp;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlBytesPerLineScrollTests : IDisposable
{
    private const int FileLength = 0x10000;

    static HexViewControlBytesPerLineScrollTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public HexViewControlBytesPerLineScrollTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private sealed class Editor(MainWindowViewModel vm, HexViewControl view)
    {
        private readonly ILogicalScrollable _scrollable = view;

        public long Cursor
        {
            get => vm.CursorPosition;
            set
            {
                vm.CursorPosition = value;
                RunLayout();
            }
        }

        public Vector Offset
        {
            get => _scrollable.Offset;
            set
            {
                _scrollable.Offset = value;
                RunLayout();
            }
        }

        public HexViewControl View => view;
        public Size Extent => _scrollable.Extent;
        public Size Viewport => _scrollable.Viewport;
        public double RowHeight => _scrollable.ScrollSize.Height;
        public double CharWidth => _scrollable.ScrollSize.Width / 4;
        public double DataTop => Extent.Height - (FileLength / view.BytesPerLine + 1) * RowHeight;
        public double MaxOffsetX => Math.Max(0, Extent.Width - Viewport.Width);
        public double MaxOffsetY => Extent.Height - Viewport.Height;

        public void Switch(int bytesPerLine)
        {
            view.BytesPerLine = bytesPerLine;
            RunLayout();
        }
    }

    private Task RunAsync(int bytesPerLine, Action<Editor> test, double width = 1400) =>
        HeadlessTestApp.RunAsync(async () =>
        {
            var path = Path.Combine(_tempDir, "a.bin");
            File.WriteAllBytes(path, new byte[FileLength]);
            var vm = CreateViewModel();
            await vm.OpenFileAsync(path);
            // Without a theme, the ScrollViewer has no template, so it neither clamps the offset nor shows scroll bars
            var theme = new FluentTheme();
            Application.Current!.Styles.Add(theme);
            var window = new MainWindow(isMacOS: false) { DataContext = vm, Width = width, Height = 500 };
            window.Show();
            window.HexView.BytesPerLine = bytesPerLine;
            RunLayout();
            try
            {
                test(new Editor(vm, window.HexView));
            }
            finally
            {
                await vm.DisposeDocumentAsync();
                await CloseAsync(window);
                Application.Current!.Styles.Remove(theme);
            }
        });

    [Theory]
    [InlineData(16, 8, 0x2000)]
    [InlineData(16, 32, 0x2000)]
    [InlineData(32, 8, 0x2000)]
    [InlineData(8, 32, 0x2000)]
    [InlineData(16, 32, 0xC000)]
    [InlineData(8, 32, 0xC000)]
    public Task VisibleCursor_StaysAtTheSameHeight(int from, int to, int row) => RunAsync(from, editor =>
    {
        editor.Cursor = row + 4;
        editor.Offset = new Vector(0, (row / from - 5) * editor.RowHeight);

        editor.Switch(to);

        Assert.Equal((row / to - 5) * editor.RowHeight, editor.Offset.Y, 3);
        Assert.Equal(row + 4, editor.Cursor);
    });

    [Theory]
    [InlineData(16, 8, 0x2000)]
    [InlineData(16, 32, 0x2000)]
    [InlineData(32, 8, 0x2000)]
    [InlineData(8, 32, 0x2000)]
    [InlineData(16, 32, 0xC000)]
    [InlineData(8, 32, 0xC000)]
    public Task HiddenCursor_KeepsTheFirstRow(int from, int to, int row) => RunAsync(from, editor =>
    {
        editor.Offset = new Vector(0, row / from * editor.RowHeight + 7);

        editor.Switch(to);

        Assert.Equal(row / to * editor.RowHeight + 7, editor.Offset.Y, 3);
        Assert.Equal(0, editor.Cursor);
    });

    [Fact]
    public Task AtTheEnd_DoesNotScrollPastTheEnd() => RunAsync(8, editor =>
    {
        editor.Cursor = FileLength;

        editor.Switch(32);

        Assert.Equal(editor.MaxOffsetY, editor.Offset.Y, 3);
        Assert.True(editor.View.IsCursorRowVisible);
    });

    [Fact]
    public Task NearTheStart_StaysAtTheTop() => RunAsync(8, editor =>
    {
        editor.Cursor = 0x20;

        editor.Switch(32);

        Assert.Equal(0, editor.Offset.Y);
        Assert.True(editor.View.IsCursorRowVisible);
    });

    [Fact]
    public Task CursorOnAHiddenColumn_IsScrolledIntoView() => RunAsync(8, editor =>
    {
        editor.Cursor = 0x1F;
        Assert.Equal(0, editor.Offset.X);

        editor.Switch(32);

        var cellRight = editor.View.AsciiStartX - 12 - editor.CharWidth;
        Assert.Equal(cellRight - editor.Viewport.Width, editor.Offset.X, 3);
    }, width: 900);

    [Fact]
    public Task NarrowerRows_ClampOnlyTheHorizontalOffset() => RunAsync(32, editor =>
    {
        editor.Cursor = 0x8000;
        editor.Offset = new Vector(editor.MaxOffsetX, 0x2000 / 32 * editor.RowHeight);
        Assert.True(editor.Offset.X > 0);

        editor.Switch(8);

        Assert.InRange(editor.Offset.X, 0, editor.MaxOffsetX);
        Assert.Equal(0x2000 / 8 * editor.RowHeight, editor.Offset.Y, 3);
    }, width: 900);

    [Fact]
    public Task BottomRowCursor_StaysAboveTheHorizontalScrollBar() => RunAsync(16, editor =>
    {
        editor.Cursor = 0x8000;
        var viewportHeight = editor.Viewport.Height;

        editor.Switch(32);

        Assert.True(editor.Viewport.Height < viewportHeight);
        var rowBottom = editor.DataTop + (0x8000 / 32 + 1) * editor.RowHeight - editor.Offset.Y;
        Assert.InRange(rowBottom, 0, editor.Viewport.Height);
    });
}
