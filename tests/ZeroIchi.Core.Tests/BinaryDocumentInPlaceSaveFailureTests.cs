using ZeroIchi.Models;
using ZeroIchi.Models.Commands;

namespace ZeroIchi.Tests;

public sealed class BinaryDocumentInPlaceSaveFailureTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public BinaryDocumentInPlaceSaveFailureTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private string CreateTestFile(byte[] content)
    {
        var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, content);
        return path;
    }

    private static void WriteByte(BinaryDocument doc, long index, byte value) =>
        doc.ExecuteCommand(new WriteByteCommand(doc, index, value, cursorPositionBefore: 0, cursorPositionAfter: 0));

    private static void AppendByte(BinaryDocument doc, byte value) =>
        doc.ExecuteCommand(new AppendByteCommand(doc, value, cursorPositionBefore: doc.FileSize, cursorPositionAfter: doc.FileSize + 1));

    private static byte[] ReadAll(BinaryDocument doc)
    {
        var bytes = new byte[doc.FileSize];
        doc.Buffer.ReadBytes(0, bytes, 0, bytes.Length);
        return bytes;
    }

    private BinaryDocument FailToRestoreTheLength(out string path, bool failsLengthAfterFailure = false)
    {
        path = CreateTestFile([1, 2, 3, 4]);
        var doc = BinaryDocument.Open(path);
        try
        {
            WriteByte(doc, 0, 0xAA);
            AppendByte(doc, 0xCC);
            doc.InPlaceStreamWrapper = s => new FailingStream(
                s, failingWrite: 2, keepFailing: true, failsShrink: true, failsLengthAfterFailure: failsLengthAfterFailure);

            Assert.Throws<IOException>(() => doc.Save());
            Assert.Equal([0xAA, 2, 3, 4, 0], File.ReadAllBytes(path));
            return doc;
        }
        catch
        {
            doc.Dispose();
            throw;
        }
    }

    [Fact]
    public async Task Save_WhenWriteFailsMidway_RestoresFileAndUndoRestoresOriginal()
    {
        byte[] original = [1, 2, 3, 4, 5, 6];
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        WriteByte(doc, 1, 0xAA);
        WriteByte(doc, 4, 0xBB);
        doc.InPlaceStreamWrapper = s => new FailingStream(s, failingWrite: 2, keepFailing: false);

        Assert.Throws<IOException>(() => doc.Save());

        Assert.Equal(original, await File.ReadAllBytesAsync(path));
        Assert.True(doc.IsModified);
        Assert.Equal([1, 0xAA, 3, 4, 0xBB, 6], ReadAll(doc));

        doc.Undo();
        doc.Undo();

        Assert.False(doc.IsModified);
        Assert.Equal(original, ReadAll(doc));
    }

    [Fact]
    public async Task Save_WhenWriteFailsAfterExtending_RestoresFileLength()
    {
        byte[] original = [1, 2, 3, 4];
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        WriteByte(doc, 0, 0xAA);
        doc.ExecuteCommand(new AppendByteCommand(doc, 0xCC, cursorPositionBefore: 4, cursorPositionAfter: 5));
        doc.InPlaceStreamWrapper = s => new FailingStream(s, failingWrite: 2, keepFailing: false);

        Assert.Throws<IOException>(() => doc.Save());

        Assert.Equal(original, await File.ReadAllBytesAsync(path));
        Assert.True(doc.CanUndo);
    }

    [Fact]
    public void Save_WhenRestoreAlsoFails_ClearsHistoryAndStaysModified()
    {
        var path = CreateTestFile([1, 2, 3, 4, 5, 6]);
        using var doc = BinaryDocument.Open(path);
        WriteByte(doc, 1, 0xAA);
        WriteByte(doc, 4, 0xBB);
        doc.InPlaceStreamWrapper = s => new FailingStream(s, failingWrite: 2, keepFailing: true);
        var changedCount = 0;
        doc.Changed += (_, _) => changedCount++;

        Assert.Throws<IOException>(() => doc.Save());

        Assert.False(doc.CanUndo);
        Assert.False(doc.CanRedo);
        Assert.True(doc.IsModified);
        Assert.Equal([1, 0xAA, 3, 4, 0xBB, 6], ReadAll(doc));
        Assert.Equal(1, changedCount);
    }

    [Fact]
    public async Task SaveAsync_WhenRestoreAlsoFails_ClearsHistoryAndStaysModified()
    {
        var path = CreateTestFile([1, 2, 3, 4, 5, 6]);
        using var doc = BinaryDocument.Open(path);
        WriteByte(doc, 1, 0xAA);
        WriteByte(doc, 4, 0xBB);
        doc.InPlaceStreamWrapper = s => new FailingStream(s, failingWrite: 2, keepFailing: true);
        var changedCount = 0;
        doc.Changed += (_, _) => changedCount++;

        await Assert.ThrowsAsync<IOException>(() => doc.SaveAsync());

        Assert.False(doc.CanUndo);
        Assert.True(doc.IsModified);
        Assert.Equal([1, 0xAA, 3, 4, 0xBB, 6], ReadAll(doc));
        Assert.Equal(1, changedCount);
    }

    [Fact]
    public void Save_WhenFileCannotBeOpened_KeepsHistory()
    {
        var path = CreateTestFile([1, 2, 3]);
        using var doc = BinaryDocument.Open(path);
        WriteByte(doc, 1, 0xAA);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Throws<IOException>(() => doc.Save());
        }

        Assert.True(doc.CanUndo);
        doc.Undo();
        Assert.Equal([1, 2, 3], ReadAll(doc));
    }

    [Fact]
    public async Task Save_WhenTheFirstRangeCannotBeRestored_RestoresTheRestAndTheLength()
    {
        var path = CreateTestFile([1, 2, 3, 4, 5, 6]);
        using var doc = BinaryDocument.Open(path);
        WriteByte(doc, 1, 0xAA);
        WriteByte(doc, 4, 0xBB);
        doc.ExecuteCommand(new AppendByteCommand(doc, 0xCC, cursorPositionBefore: 6, cursorPositionAfter: 7));
        doc.InPlaceStreamWrapper = s => new FailingStream(s, n => n is 3 or 4);

        Assert.Throws<IOException>(() => doc.Save());

        Assert.Equal([1, 0xAA, 3, 4, 5, 6], await File.ReadAllBytesAsync(path));
        Assert.False(doc.CanUndo);
        Assert.Equal([1, 0xAA, 3, 4, 0xBB, 6, 0xCC], ReadAll(doc));
    }

    [Fact]
    public async Task Save_AfterWriteAndRestoreFail_SavesOnceTheFaultClears()
    {
        var path = CreateTestFile([1, 2, 3, 4]);
        using var doc = BinaryDocument.Open(path);
        WriteByte(doc, 0, 0xAA);
        doc.ExecuteCommand(new AppendByteCommand(doc, 0xCC, cursorPositionBefore: 4, cursorPositionAfter: 5));
        doc.InPlaceStreamWrapper = s => new FailingStream(s, failingWrite: 2, keepFailing: true);

        Assert.Throws<IOException>(() => doc.Save());
        Assert.Equal([0xAA, 2, 3, 4], await File.ReadAllBytesAsync(path));

        doc.InPlaceStreamWrapper = null;
        doc.Save();

        Assert.Equal([0xAA, 2, 3, 4, 0xCC], await File.ReadAllBytesAsync(path));
        Assert.False(doc.IsModified);
    }

    [Fact]
    public async Task SaveAs_AfterWriteAndRestoreFail_SavesToANewPath()
    {
        var path = CreateTestFile([1, 2, 3, 4]);
        using var doc = BinaryDocument.Open(path);
        WriteByte(doc, 0, 0xAA);
        doc.ExecuteCommand(new AppendByteCommand(doc, 0xCC, cursorPositionBefore: 4, cursorPositionAfter: 5));
        doc.InPlaceStreamWrapper = s => new FailingStream(s, failingWrite: 2, keepFailing: true);
        Assert.Throws<IOException>(() => doc.Save());

        doc.InPlaceStreamWrapper = null;
        var newPath = Path.Combine(_tempDir, "saved-as.bin");
        await doc.SaveAsAsync(newPath);

        Assert.Equal([0xAA, 2, 3, 4, 0xCC], await File.ReadAllBytesAsync(newPath));
        Assert.Equal(newPath, doc.FilePath);
    }

    [Fact]
    public async Task Save_AfterTheLengthCannotBeRestored_SavesOnceTheFaultClears()
    {
        using var doc = FailToRestoreTheLength(out var path);
        Assert.True(doc.IsModified);

        doc.InPlaceStreamWrapper = null;
        doc.Save();

        Assert.Equal([0xAA, 2, 3, 4, 0xCC], await File.ReadAllBytesAsync(path));
        Assert.False(doc.IsModified);
    }

    [Fact]
    public async Task SaveAs_AfterTheLengthCannotBeRestored_SavesToANewPath()
    {
        using var doc = FailToRestoreTheLength(out _);

        doc.InPlaceStreamWrapper = null;
        var newPath = Path.Combine(_tempDir, "saved-as.bin");
        await doc.SaveAsAsync(newPath);

        Assert.Equal([0xAA, 2, 3, 4, 0xCC], await File.ReadAllBytesAsync(newPath));
    }

    [Fact]
    public async Task Save_WithShiftAfterTheLengthCannotBeRestored_ReplacesTheFile()
    {
        using var doc = FailToRestoreTheLength(out var path);

        doc.InPlaceStreamWrapper = null;
        doc.ExecuteCommand(new InsertBytesCommand(doc, 0, [0xEE], cursorPositionBefore: 0, cursorPositionAfter: 1));
        doc.Save();

        Assert.Equal([0xEE, 0xAA, 2, 3, 4, 0xCC], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public void CreateSequentialSnapshot_AfterTheLengthCannotBeRestored_ReadsTheDocument()
    {
        using var doc = FailToRestoreTheLength(out _);

        using (var snapshot = doc.CreateSequentialSnapshot())
        {
            var bytes = new byte[snapshot.Length];
            snapshot.ReadBytes(0, bytes, 0, bytes.Length);
            Assert.Equal([0xAA, 2, 3, 4, 0xCC], bytes);
        }

        Assert.Equal(0, doc.LiveSnapshotCount);
    }

    [Fact]
    public async Task Save_AfterOnlyTheAppendIsLeftAndThenDeleted_ShrinksTheFile()
    {
        var path = CreateTestFile([1, 2, 3, 4]);
        using var doc = BinaryDocument.Open(path);
        AppendByte(doc, 0xCC);
        doc.InPlaceStreamWrapper = s => new FailingStream(s, failingWrite: 1, keepFailing: true, failsShrink: true);

        Assert.Throws<IOException>(() => doc.Save());
        Assert.Equal([1, 2, 3, 4, 0], await File.ReadAllBytesAsync(path));

        doc.ExecuteCommand(new DeleteBytesCommand(doc, 4, 1, 5, 4));
        Assert.True(doc.IsModified);

        doc.InPlaceStreamWrapper = null;
        doc.Save();

        Assert.Equal([1, 2, 3, 4], await File.ReadAllBytesAsync(path));
        Assert.False(doc.IsModified);
    }

    [Fact]
    public async Task Save_WhenAShrinkingRetryAlsoFails_SavesOnceTheFaultClears()
    {
        var path = CreateTestFile([1, 2, 3, 4]);
        using var doc = BinaryDocument.Open(path);
        WriteByte(doc, 0, 0xAA);
        AppendByte(doc, 0xCC);
        AppendByte(doc, 0xDD);
        doc.InPlaceStreamWrapper = s => new FailingStream(s, failingWrite: 2, keepFailing: true, failsShrink: true);

        Assert.Throws<IOException>(() => doc.Save());
        Assert.Equal(6, new FileInfo(path).Length);

        doc.ExecuteCommand(new DeleteBytesCommand(doc, 5, 1, 6, 5));
        Assert.Throws<IOException>(() => doc.Save());
        Assert.Equal(6, new FileInfo(path).Length);

        doc.InPlaceStreamWrapper = null;
        doc.Save();

        Assert.Equal([0xAA, 2, 3, 4, 0xCC], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Save_AfterTheLengthCannotBeRead_SavesOnceTheFaultClears()
    {
        using var doc = FailToRestoreTheLength(out var path, failsLengthAfterFailure: true);

        doc.InPlaceStreamWrapper = null;
        doc.Save();

        Assert.Equal([0xAA, 2, 3, 4, 0xCC], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public void Save_WhenResizedExternallyAfterTheLengthWasRestored_Throws()
    {
        if (OperatingSystem.IsWindows()) return;

        var path = CreateTestFile([1, 2, 3, 4]);
        using var doc = BinaryDocument.Open(path);
        WriteByte(doc, 0, 0xAA);
        AppendByte(doc, 0xCC);
        doc.InPlaceStreamWrapper = s => new FailingStream(s, failingWrite: 2, keepFailing: true);

        Assert.Throws<IOException>(() => doc.Save());
        Assert.Equal(4, new FileInfo(path).Length);

        doc.InPlaceStreamWrapper = null;
        TestFiles.ResizeFromAnotherHandle(path, 5);

        var ex = Assert.Throws<IOException>(() => doc.Save());
        Assert.Equal("The file was resized by another program.", ex.Message);
        Assert.Equal(5, new FileInfo(path).Length);
    }

    [Fact]
    public void Save_AfterTheLengthCannotBeRead_RejectsOtherLengths()
    {
        if (OperatingSystem.IsWindows()) return;

        using var doc = FailToRestoreTheLength(out var path, failsLengthAfterFailure: true);

        doc.InPlaceStreamWrapper = null;
        TestFiles.ResizeFromAnotherHandle(path, 6);

        var ex = Assert.Throws<IOException>(() => doc.Save());
        Assert.Equal("The file was resized by another program.", ex.Message);
    }

    [Fact]
    public async Task Save_AfterTheLengthCannotBeRead_AcceptsTheLoadedLength()
    {
        if (OperatingSystem.IsWindows()) return;

        using var doc = FailToRestoreTheLength(out var path, failsLengthAfterFailure: true);

        doc.InPlaceStreamWrapper = null;
        TestFiles.ResizeFromAnotherHandle(path, 4);
        doc.Save();

        Assert.Equal([0xAA, 2, 3, 4, 0xCC], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public void Save_AfterARetryRestoresTheFile_ForgetsTheLeftLength()
    {
        if (OperatingSystem.IsWindows()) return;

        using var doc = FailToRestoreTheLength(out var path);

        doc.InPlaceStreamWrapper = s => new FailingStream(s, failingWrite: 2, keepFailing: false);
        Assert.Throws<IOException>(() => doc.Save());
        Assert.Equal(4, new FileInfo(path).Length);

        doc.InPlaceStreamWrapper = null;
        TestFiles.ResizeFromAnotherHandle(path, 5);

        var ex = Assert.Throws<IOException>(() => doc.Save());
        Assert.Equal("The file was resized by another program.", ex.Message);
    }

    private sealed class FailingStream(
        Stream inner, Func<int, bool> failsWrite, bool failsShrink = false, bool failsLengthAfterFailure = false) : Stream
    {
        private int _writeCount;
        private bool _failed;

        public FailingStream(
            Stream inner, int failingWrite, bool keepFailing, bool failsShrink = false, bool failsLengthAfterFailure = false)
            : this(inner, n => n == failingWrite || (keepFailing && n > failingWrite), failsShrink, failsLengthAfterFailure)
        {
        }

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;

        public override long Length =>
            failsLengthAfterFailure && _failed ? throw new IOException("Injected length failure") : inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            _writeCount++;
            if (failsWrite(_writeCount))
            {
                _failed = true;
                throw new IOException("Injected write failure");
            }
            inner.Write(buffer, offset, count);
        }

        public override void SetLength(long value)
        {
            if (failsShrink && value < inner.Length)
            {
                _failed = true;
                throw new IOException("Injected set-length failure");
            }
            inner.SetLength(value);
        }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    }
}
