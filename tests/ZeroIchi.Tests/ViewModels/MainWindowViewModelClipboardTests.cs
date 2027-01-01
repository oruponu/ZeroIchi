using System.Runtime.InteropServices;
using System.Text;
using ZeroIchi.Services;
using ZeroIchi.ViewModels;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.ViewModels;

public sealed class MainWindowViewModelClipboardTests : IDisposable
{
    private const string CopyFailed = "クリップボードにコピーできませんでした";
    private const string PasteFailed = "クリップボードから貼り付けられませんでした";

    static MainWindowViewModelClipboardTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public MainWindowViewModelClipboardTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private async Task<(MainWindowViewModel Vm, FakeClipboardService Clipboard)> OpenAsync(byte[] content)
    {
        var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, content);

        var clipboard = new FakeClipboardService();
        var vm = CreateViewModel(clipboard: clipboard);
        vm.ClipboardStatusDuration = TimeSpan.FromHours(1);
        await vm.OpenFileAsync(path);
        return (vm, clipboard);
    }

    private static TaskCompletionSource Failure(Type exceptionType)
    {
        var source = new TaskCompletionSource();
        source.SetException((Exception)Activator.CreateInstance(exceptionType)!);
        return source;
    }

    private static byte[] ReadAll(MainWindowViewModel vm)
    {
        var buffer = vm.Document!.Buffer;
        var bytes = new byte[buffer.Length];
        buffer.ReadBytes(0, bytes, 0, bytes.Length);
        return bytes;
    }

    private sealed class FakeClipboardService : IClipboardService
    {
        public byte[]? Bytes { get; private set; }
        public string? Text { get; private set; }

        public void SetTextFromOtherApp(string text)
        {
            Bytes = null;
            Text = text;
        }

        public TaskCompletionSource? PendingWrite { get; set; }

        public async Task SetBytesAsync(byte[] bytes, string? text)
        {
            if (PendingWrite is not null)
                await PendingWrite.Task;
            Bytes = bytes;
            Text = text;
        }

        public Task SetTextAsync(string text) => Task.CompletedTask;

        public TaskCompletionSource? PendingRead { get; set; }
        public TaskCompletionSource? PendingTextRead { get; set; }
        public int TextReadCount { get; private set; }

        public async Task<byte[]?> TryGetBytesAsync()
        {
            if (PendingRead is not null)
                await PendingRead.Task;
            return Bytes;
        }

        public async Task<string?> GetTextAsync()
        {
            TextReadCount++;
            if (PendingTextRead is not null)
                await PendingTextRead.Task;
            return Text;
        }
    }

    [Fact]
    public async Task Copy_WritesSelectedBytesAndHexText()
    {
        var (vm, clipboard) = await OpenAsync([0x00, 0x10, 0x20, 0xFF]);
        try
        {
            vm.SelectionStart = 1;
            vm.SelectionLength = 3;

            await vm.CopyCommand.ExecuteAsync(null);

            Assert.Equal([0x10, 0x20, 0xFF], clipboard.Bytes);
            Assert.Equal("10 20 FF", clipboard.Text);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Cut_WritesBytesAndRemovesSelection()
    {
        var (vm, clipboard) = await OpenAsync([0x00, 0x10, 0x20, 0xFF]);
        try
        {
            vm.SelectionStart = 1;
            vm.SelectionLength = 2;

            await vm.CutCommand.ExecuteAsync(null);

            Assert.Equal([0x10, 0x20], clipboard.Bytes);
            Assert.Equal([0x00, 0xFF], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Cut_DeletesCopiedRange_WhenSelectionChangesDuringClipboardWrite()
    {
        var (vm, clipboard) = await OpenAsync([0x00, 0x10, 0x20, 0xFF]);
        try
        {
            vm.SelectionStart = 1;
            vm.SelectionLength = 2;
            clipboard.PendingWrite = new TaskCompletionSource();

            var cut = vm.CutCommand.ExecuteAsync(null);
            vm.SelectionStart = 3;
            vm.SelectionLength = 1;
            clipboard.PendingWrite.SetResult();
            await cut;

            Assert.Equal([0x10, 0x20], clipboard.Bytes);
            Assert.Equal([0x00, 0xFF], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Cut_KeepsData_WhenDataChangesDuringClipboardWrite()
    {
        var (vm, clipboard) = await OpenAsync([0x00, 0x10, 0x20, 0xFF]);
        try
        {
            vm.SelectionStart = 1;
            vm.SelectionLength = 2;
            clipboard.PendingWrite = new TaskCompletionSource();

            var cut = vm.CutCommand.ExecuteAsync(null);
            vm.OnByteModified(3, 0xEE, cursorPositionAfter: 4);
            clipboard.PendingWrite.SetResult();
            await cut;

            Assert.Equal([0x10, 0x20], clipboard.Bytes);
            Assert.Equal([0x00, 0x10, 0x20, 0xEE], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Cut_KeepsNewDocument_WhenDocumentIsReplacedDuringClipboardWrite()
    {
        var (vm, clipboard) = await OpenAsync([0x00, 0x10, 0x20, 0xFF]);
        var original = vm.Document;
        vm.SelectionStart = 1;
        vm.SelectionLength = 2;
        clipboard.PendingWrite = new TaskCompletionSource();

        var cut = vm.CutCommand.ExecuteAsync(null);
        var otherPath = Path.Combine(_tempDir, "other.bin");
        File.WriteAllBytes(otherPath, [0xA0, 0xA1, 0xA2, 0xA3]);
        await vm.OpenFileAsync(otherPath);
        try
        {
            clipboard.PendingWrite.SetResult();
            await cut;

            Assert.NotSame(original, vm.Document);
            Assert.Equal([0xA0, 0xA1, 0xA2, 0xA3], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Theory]
    [InlineData(typeof(COMException))]
    [InlineData(typeof(TimeoutException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(OperationCanceledException))]
    public async Task Copy_WhenTheClipboardIsUnavailable_ShowsTheFailure(Type exceptionType)
    {
        var (vm, clipboard) = await OpenAsync([0x00, 0x10, 0x20, 0xFF]);
        try
        {
            vm.SelectionLength = 2;
            clipboard.PendingWrite = Failure(exceptionType);

            await vm.CopyCommand.ExecuteAsync(null);

            Assert.Equal(CopyFailed, vm.ClipboardStatusText);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Copy_AfterAFailedCopy_HidesTheFailure()
    {
        var (vm, clipboard) = await OpenAsync([0x00, 0x10, 0x20, 0xFF]);
        try
        {
            vm.SelectionLength = 2;
            clipboard.PendingWrite = Failure(typeof(COMException));
            await vm.CopyCommand.ExecuteAsync(null);
            Assert.Equal(CopyFailed, vm.ClipboardStatusText);

            clipboard.PendingWrite = null;
            await vm.CopyCommand.ExecuteAsync(null);

            Assert.Empty(vm.ClipboardStatusText);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Cut_WhenTheClipboardIsUnavailable_KeepsTheSelectionAndShowsTheFailure()
    {
        var (vm, clipboard) = await OpenAsync([0x00, 0x10, 0x20, 0xFF]);
        try
        {
            vm.SelectionStart = 1;
            vm.SelectionLength = 2;
            clipboard.PendingWrite = Failure(typeof(COMException));

            await vm.CutCommand.ExecuteAsync(null);

            Assert.Equal([0x00, 0x10, 0x20, 0xFF], ReadAll(vm));
            Assert.False(vm.CanUndo);
            Assert.Equal(1, vm.SelectionStart);
            Assert.Equal(2, vm.SelectionLength);
            Assert.Equal(CopyFailed, vm.ClipboardStatusText);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_InsertsAtStartPosition_WhenSelectionChangesDuringClipboardRead()
    {
        var (vm, clipboard) = await OpenAsync([0x11, 0x22, 0x33, 0x44]);
        try
        {
            await clipboard.SetBytesAsync([0xFF], null);
            clipboard.PendingRead = new TaskCompletionSource();
            vm.CursorPosition = 1;
            vm.SelectionStart = 1;
            vm.SelectionLength = 1;

            var paste = vm.PasteCommand.ExecuteAsync(null);
            vm.SelectAllCommand.Execute(null);
            clipboard.PendingRead.SetResult();
            await paste;

            Assert.Equal([0x11, 0xFF, 0x22, 0x33, 0x44], ReadAll(vm));
            Assert.Equal(2, vm.CursorPosition);
            Assert.Equal(2, vm.SelectionStart);
            Assert.Equal(1, vm.SelectionLength);

            vm.UndoCommand.Execute(null);

            Assert.Equal([0x11, 0x22, 0x33, 0x44], ReadAll(vm));
            Assert.Equal(1, vm.CursorPosition);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_ReplacesStartSelection_WhenCursorMovesDuringClipboardRead()
    {
        var (vm, clipboard) = await OpenAsync([0x11, 0x22, 0x33, 0x44]);
        try
        {
            await clipboard.SetBytesAsync([0xFF], null);
            clipboard.PendingRead = new TaskCompletionSource();
            vm.CursorPosition = 1;
            vm.SelectionStart = 1;
            vm.SelectionLength = 2;

            var paste = vm.PasteCommand.ExecuteAsync(null);
            vm.CursorPosition = 3;
            vm.SelectionStart = 3;
            vm.SelectionLength = 1;
            clipboard.PendingRead.SetResult();
            await paste;

            Assert.Equal([0x11, 0xFF, 0x44], ReadAll(vm));
            Assert.Equal(2, vm.CursorPosition);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_FromText_InsertsAtStartPosition_WhenSelectionChangesDuringClipboardRead()
    {
        var (vm, clipboard) = await OpenAsync([0x11, 0x22, 0x33, 0x44]);
        try
        {
            clipboard.SetTextFromOtherApp("FF");
            clipboard.PendingTextRead = new TaskCompletionSource();
            vm.CursorPosition = 1;
            vm.SelectionStart = 1;
            vm.SelectionLength = 1;

            var paste = vm.PasteCommand.ExecuteAsync(null);
            Assert.Equal(1, clipboard.TextReadCount);
            vm.SelectAllCommand.Execute(null);
            clipboard.PendingTextRead.SetResult();
            await paste;

            Assert.Equal([0x11, 0xFF, 0x22, 0x33, 0x44], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_AtEnd_LeavesEmptySelection_WhenSelectionChangesDuringClipboardRead()
    {
        var (vm, clipboard) = await OpenAsync([0x11, 0x22, 0x33, 0x44]);
        try
        {
            await clipboard.SetBytesAsync([0xFF], null);
            clipboard.PendingRead = new TaskCompletionSource();
            vm.CursorPosition = 4;
            vm.SelectionStart = 4;
            vm.SelectionLength = 0;

            var paste = vm.PasteCommand.ExecuteAsync(null);
            vm.SelectAllCommand.Execute(null);
            clipboard.PendingRead.SetResult();
            await paste;

            Assert.Equal([0x11, 0x22, 0x33, 0x44, 0xFF], ReadAll(vm));
            Assert.Equal(5, vm.CursorPosition);
            Assert.Equal(5, vm.SelectionStart);
            Assert.Equal(0, vm.SelectionLength);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_KeepsData_WhenDataChangesDuringClipboardRead()
    {
        var (vm, clipboard) = await OpenAsync([0x11, 0x22, 0x33, 0x44]);
        try
        {
            await clipboard.SetBytesAsync([0xFF], null);
            clipboard.PendingRead = new TaskCompletionSource();
            vm.CursorPosition = 1;
            vm.SelectionStart = 1;
            vm.SelectionLength = 1;

            var paste = vm.PasteCommand.ExecuteAsync(null);
            vm.OnByteModified(3, 0xEE, cursorPositionAfter: 4);
            clipboard.PendingRead.SetResult();
            await paste;

            Assert.Equal([0x11, 0x22, 0x33, 0xEE], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_DoesNotPaste_WhenEditIsUndoneDuringClipboardRead()
    {
        var (vm, clipboard) = await OpenAsync([0x11, 0x22, 0x33, 0x44]);
        try
        {
            await clipboard.SetBytesAsync([0xFF], null);
            clipboard.PendingRead = new TaskCompletionSource();
            vm.CursorPosition = 1;
            vm.SelectionStart = 1;
            vm.SelectionLength = 1;

            var paste = vm.PasteCommand.ExecuteAsync(null);
            vm.OnByteModified(3, 0xEE, cursorPositionAfter: 4);
            vm.UndoCommand.Execute(null);
            clipboard.PendingRead.SetResult();
            await paste;

            Assert.Equal([0x11, 0x22, 0x33, 0x44], ReadAll(vm));
            Assert.True(vm.CanRedo);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_WhenTheClipboardIsUnavailable_KeepsTheSelectionAndShowsTheFailure()
    {
        var (vm, clipboard) = await OpenAsync([0x11, 0x22, 0x33, 0x44]);
        try
        {
            vm.SelectionStart = 1;
            vm.SelectionLength = 2;
            clipboard.PendingRead = Failure(typeof(COMException));

            await vm.PasteCommand.ExecuteAsync(null);

            Assert.Equal([0x11, 0x22, 0x33, 0x44], ReadAll(vm));
            Assert.False(vm.CanUndo);
            Assert.Equal(1, vm.SelectionStart);
            Assert.Equal(2, vm.SelectionLength);
            Assert.Equal(PasteFailed, vm.ClipboardStatusText);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_WhenTheTextCannotBeRead_ShowsTheFailure()
    {
        var (vm, clipboard) = await OpenAsync([0x11, 0x22, 0x33, 0x44]);
        try
        {
            clipboard.PendingTextRead = Failure(typeof(COMException));

            await vm.PasteCommand.ExecuteAsync(null);

            Assert.Equal([0x11, 0x22, 0x33, 0x44], ReadAll(vm));
            Assert.Equal(PasteFailed, vm.ClipboardStatusText);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_AfterAFailedPaste_HidesTheFailure()
    {
        var (vm, clipboard) = await OpenAsync([0x11]);
        try
        {
            await clipboard.SetBytesAsync([0xFF], null);
            clipboard.PendingRead = Failure(typeof(COMException));
            await vm.PasteCommand.ExecuteAsync(null);
            Assert.Equal(PasteFailed, vm.ClipboardStatusText);

            clipboard.PendingRead = null;
            await vm.PasteCommand.ExecuteAsync(null);

            Assert.Equal([0xFF, 0x11], ReadAll(vm));
            Assert.Empty(vm.ClipboardStatusText);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public void ToClipboardText_ReturnsHexText_UpToLimit()
    {
        Assert.Equal("01 02", MainWindowViewModel.ToClipboardText([0x01, 0x02], maxBytes: 2));
    }

    [Fact]
    public void ToClipboardText_ReturnsNull_WhenOverLimit()
    {
        Assert.Null(MainWindowViewModel.ToClipboardText([0x01, 0x02, 0x03], maxBytes: 2));
    }

    [Fact]
    public async Task Paste_PrefersBytesOverText()
    {
        var (vm, clipboard) = await OpenAsync([0xAA]);
        try
        {
            await clipboard.SetBytesAsync([0x01, 0x02], "FF");

            await vm.PasteCommand.ExecuteAsync(null);

            Assert.Equal([0x01, 0x02, 0xAA], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_FallsBackToHexText_WhenNoBytes()
    {
        var (vm, clipboard) = await OpenAsync([0xAA]);
        try
        {
            clipboard.SetTextFromOtherApp("10 20");

            await vm.PasteCommand.ExecuteAsync(null);

            Assert.Equal([0x10, 0x20, 0xAA], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_DoesNothing_WhenTextIsNotHex()
    {
        var (vm, clipboard) = await OpenAsync([0xAA]);
        try
        {
            clipboard.SetTextFromOtherApp("hello");

            await vm.PasteCommand.ExecuteAsync(null);

            Assert.Equal([0xAA], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_WithRangeSelection_ReplacesSelectionInOneUndoStep()
    {
        var (vm, clipboard) = await OpenAsync([0, 1, 2, 3, 4, 5]);
        try
        {
            await clipboard.SetBytesAsync([0xAA, 0xBB], null);
            vm.CursorPosition = 1;
            vm.SelectionStart = 1;
            vm.SelectionLength = 3;

            await vm.PasteCommand.ExecuteAsync(null);

            Assert.Equal([0, 0xAA, 0xBB, 4, 5], ReadAll(vm));
            Assert.Equal(3, vm.CursorPosition);

            vm.UndoCommand.Execute(null);

            Assert.Equal([0, 1, 2, 3, 4, 5], ReadAll(vm));
            Assert.False(vm.CanUndo);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_WithSelectionIncludingEndCell_ReplacesUpToEnd()
    {
        var (vm, clipboard) = await OpenAsync([0, 1, 2]);
        try
        {
            await clipboard.SetBytesAsync([0xAA, 0xBB], null);
            vm.CursorPosition = 1;
            vm.SelectionStart = 1;
            vm.SelectionLength = 3;

            await vm.PasteCommand.ExecuteAsync(null);

            Assert.Equal([0, 0xAA, 0xBB], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task Paste_WithCursorByteOnly_InsertsInOverwriteMode()
    {
        var (vm, clipboard) = await OpenAsync([0, 1, 2]);
        try
        {
            await clipboard.SetBytesAsync([0xAA], null);
            vm.IsInsertMode = false;
            vm.CursorPosition = 1;
            vm.SelectionStart = 1;
            vm.SelectionLength = 1;

            await vm.PasteCommand.ExecuteAsync(null);

            Assert.Equal([0, 0xAA, 1, 2], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task CopyThenPaste_InsertsCopiedBytes_EvenIfOtherAppLeftHexText()
    {
        var (vm, clipboard) = await OpenAsync([0x01, 0x02, 0x03]);
        try
        {
            clipboard.SetTextFromOtherApp("ff");
            vm.SelectionStart = 1;
            vm.SelectionLength = 2;
            await vm.CopyCommand.ExecuteAsync(null);
            vm.CursorPosition = 0;
            vm.SelectionStart = 0;
            vm.SelectionLength = 1;

            await vm.PasteCommand.ExecuteAsync(null);

            Assert.Equal([0x02, 0x03, 0x01, 0x02, 0x03], ReadAll(vm));
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }
}
