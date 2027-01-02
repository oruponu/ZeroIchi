using System.Text;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ZeroIchi.Controls;
using ZeroIchi.Models;
using ZeroIchi.Models.Text;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlTextEncodingTests : IDisposable
{
    static HexViewControlTextEncodingTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public HexViewControlTextEncodingTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private static byte[] CharacterCrossingTheFirstRow()
    {
        var content = new byte[0x1000];
        content[0x0F] = 0xE3;
        content[0x10] = 0x81;
        content[0x11] = 0x82;
        return content;
    }

    private async Task<(MainWindowViewModel Vm, MainWindow Window)> ShowAsync(byte[] content,
        TextColumnEncoding encoding = TextColumnEncoding.Utf8)
    {
        var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, content);

        var vm = CreateViewModel();
        await vm.OpenFileAsync(path);
        await vm.SetTextEncodingCommand.ExecuteAsync(encoding);
        var window = new MainWindow { DataContext = vm, Width = 1000, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (vm, window);
    }

    private static async Task CloseAsync(MainWindowViewModel vm, MainWindow window)
    {
        await vm.DisposeDocumentAsync();
        window.Close();
    }

    private static void Render(HexViewControl control)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(
            Math.Max(1, (int)control.Bounds.Width), Math.Max(1, (int)control.Bounds.Height)));
        bitmap.Render(control);
    }

    private static TextCell[] DecodeRow(HexViewControl control, long offset)
    {
        var cells = new TextCell[16];
        control.DecodeTextCells(offset, cells.Length, cells);
        return cells;
    }

    [Fact]
    public Task TextEncoding_FollowsTheViewModel() => HeadlessTestApp.RunAsync(async () =>
    {
        var (vm, window) = await ShowAsync(new byte[16]);
        try
        {
            Assert.Equal(TextColumnEncoding.Utf8, window.HexView.TextEncoding);

            await vm.SetTextEncodingCommand.ExecuteAsync(TextColumnEncoding.Ascii);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(TextColumnEncoding.Ascii, window.HexView.TextEncoding);
        }
        finally { await CloseAsync(vm, window); }
    });

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0xE3 })]
    [InlineData(new byte[] { 0xE3, 0x81 })]
    [InlineData(new byte[] { 0x41, 0xE3, 0x81 })]
    public Task Render_Utf8_SmallAndTruncatedFiles_DoesNotThrow(byte[] content) => HeadlessTestApp.RunAsync(async () =>
    {
        var (vm, window) = await ShowAsync(content);
        try
        {
            Render(window.HexView);
        }
        finally { await CloseAsync(vm, window); }
    });

    [Theory]
    [InlineData(TextColumnEncoding.ShiftJis)]
    [InlineData(TextColumnEncoding.Utf16Le)]
    [InlineData(TextColumnEncoding.Utf16Be)]
    public Task Render_OtherEncodings_DoesNotThrow(TextColumnEncoding encoding) => HeadlessTestApp.RunAsync(async () =>
    {
        byte[][] files =
        [
            [], [0x82], [0x41, 0x00, 0x3D], [0x3D, 0xD8, 0xFC, 0xDD], [0xB1, 0xDF],
            [.. Enumerable.Range(0, 0x1001).Select(i => (byte)(i * 167))],
        ];
        foreach (var content in files)
        {
            var (vm, window) = await ShowAsync(content, encoding);
            try
            {
                Render(window.HexView);

                window.HexView.IsUtf16Shifted = true;
                Render(window.HexView);
            }
            finally { await CloseAsync(vm, window); }
        }
    });

    [Fact]
    public Task Render_Utf8_ScrolledIntoTheMiddleOfACharacter_DoesNotThrow() => HeadlessTestApp.RunAsync(async () =>
    {
        var (vm, window) = await ShowAsync(CharacterCrossingTheFirstRow());
        try
        {
            ((IScrollable)window.HexView).Offset = new Vector(0, 30);
            Dispatcher.UIThread.RunJobs();

            Render(window.HexView);
        }
        finally { await CloseAsync(vm, window); }
    });

    [Fact]
    public Task OpenMatchedFont_FontThatCannotBeOpened_ReturnsNull() => HeadlessTestApp.RunAsync(() =>
    {
        var typeface = new Typeface(new FontFamily("fonts:App#Missing Condensed"));

        Assert.Null(HexViewControl.OpenMatchedFont(typeface));
        return Task.CompletedTask;
    });

    [Fact]
    public Task OpenMatchedFont_NameThatOnlyTheSystemFontsKnow_ReturnsTheLoadedFont() => HeadlessTestApp.RunAsync(() =>
    {
        var inter = new Typeface(new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter")).GlyphTypeface;
        ((FontCollectionBase)FontManager.Current.SystemFonts).TryAddGlyphTypeface(inter);
        var typeface = new Typeface(new FontFamily($"fonts:App#{inter.FamilyName}"));

        Assert.Same(inter, HexViewControl.OpenMatchedFont(typeface));
        return Task.CompletedTask;
    });

    [Fact]
    public Task DecodeTextCells_RowStartingInsideACharacter_IsContinuation() => HeadlessTestApp.RunAsync(async () =>
    {
        var (vm, window) = await ShowAsync(CharacterCrossingTheFirstRow());
        try
        {
            var cells = DecodeRow(window.HexView, 0x10);

            Assert.Equal(new TextCell(TextCellKind.Continuation, 0x3042, 3, 1), cells[0]);
            Assert.Equal(new TextCell(TextCellKind.Continuation, 0x3042, 3, 2), cells[1]);
        }
        finally { await CloseAsync(vm, window); }
    });

    [Fact]
    public Task DecodeTextCells_ShiftJisRowStartingAtATrailByte_IsContinuation() => HeadlessTestApp.RunAsync(async () =>
    {
        var content = new byte[0x100];
        content[0x0F] = 0x95;
        content[0x10] = 0x5C;
        var (vm, window) = await ShowAsync(content, TextColumnEncoding.ShiftJis);
        try
        {
            var cells = DecodeRow(window.HexView, 0x10);

            Assert.Equal(new TextCell(TextCellKind.Continuation, '表', 2, 1), cells[0]);
        }
        finally { await CloseAsync(vm, window); }
    });

    [Fact]
    public Task DecodeTextCells_AfterTogglingTheUtf16Shift_ReadsTextAtOddOffsets() => HeadlessTestApp.RunAsync(async () =>
    {
        var content = new byte[0x100];
        content[0x0F] = 0x71;
        content[0x10] = 0x67;
        var (vm, window) = await ShowAsync(content, TextColumnEncoding.Utf16Le);
        try
        {
            Assert.NotEqual('東', DecodeRow(window.HexView, 0x10)[0].CodePoint);

            vm.ToggleUtf16ShiftCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(new TextCell(TextCellKind.Continuation, '東', 2, 1), DecodeRow(window.HexView, 0x10)[0]);
        }
        finally { await CloseAsync(vm, window); }
    });

    [Fact]
    public Task Render_Utf8_AfterInsertingAByte_DoesNotThrow() => HeadlessTestApp.RunAsync(async () =>
    {
        var (vm, window) = await ShowAsync(CharacterCrossingTheFirstRow());
        try
        {
            vm.OnByteModified(0, 0x41, 1, isInsert: true, ByteInputPart.Whole);
            Dispatcher.UIThread.RunJobs();

            Render(window.HexView);
        }
        finally { await CloseAsync(vm, window); }
    });

    [Fact]
    public Task DecodeTextCells_AfterInsertingAByte_SeesTheShiftedBytes() => HeadlessTestApp.RunAsync(async () =>
    {
        var (vm, window) = await ShowAsync(CharacterCrossingTheFirstRow());
        try
        {
            DecodeRow(window.HexView, 0x10);

            vm.OnByteModified(0, 0x41, 1, isInsert: true, ByteInputPart.Whole);
            Dispatcher.UIThread.RunJobs();
            var cells = DecodeRow(window.HexView, 0x10);

            Assert.Equal(new TextCell(TextCellKind.Lead, 0x3042, 3, 0), cells[0]);
            Assert.Equal(new TextCell(TextCellKind.Continuation, 0x3042, 3, 1), cells[1]);
            Assert.Equal(new TextCell(TextCellKind.Continuation, 0x3042, 3, 2), cells[2]);
        }
        finally { await CloseAsync(vm, window); }
    });
}
