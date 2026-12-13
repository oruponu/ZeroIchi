using System.Collections.Concurrent;
using ZeroIchi.Models;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.Commands;

namespace ZeroIchi.Tests;

public sealed class BinaryDocumentBackgroundSaveTests : IDisposable
{
    private const int FileLength = 262144;

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public BinaryDocumentBackgroundSaveTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private sealed class RecordingProgress : IProgress<long>
    {
        private readonly object _lock = new();
        private readonly List<long> _values = [];

        public void Report(long value)
        {
            lock (_lock)
                _values.Add(value);
        }

        public long[] Values
        {
            get
            {
                lock (_lock)
                    return [.. _values];
            }
        }
    }

    private sealed class FreshInstancePumpContext : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue;

        public FreshInstancePumpContext() : this(new BlockingCollection<(SendOrPostCallback, object?)>())
        {
        }

        private FreshInstancePumpContext(BlockingCollection<(SendOrPostCallback, object?)> queue) => _queue = queue;

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public override SynchronizationContext CreateCopy() => new FreshInstancePumpContext(_queue);

        public void Run(Func<Task> action, Action beforeEachCallback)
        {
            var previous = Current;
            try
            {
                SetSynchronizationContext(this);
                var task = action();
                task.ContinueWith(_ => _queue.CompleteAdding(), TaskScheduler.Default);
                foreach (var (callback, state) in _queue.GetConsumingEnumerable())
                {
                    SetSynchronizationContext(new FreshInstancePumpContext(_queue));
                    beforeEachCallback();
                    callback(state);
                }
                task.GetAwaiter().GetResult();
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }
    }

    private sealed class WriteGate : IDisposable
    {
        private readonly ManualResetEventSlim _blocked = new();
        private readonly ManualResetEventSlim _open = new();

        public Stream Wrap(Stream inner) => new GatedStream(inner, this);

        public void Block(string source, string destination) => Wait();

        public bool WaitUntilBlocked() => _blocked.Wait(TimeSpan.FromSeconds(10));

        public void Open() => _open.Set();

        public void Dispose()
        {
            _open.Set();
            _blocked.Dispose();
            _open.Dispose();
        }

        private void Wait()
        {
            _blocked.Set();
            _open.Wait(TimeSpan.FromSeconds(10));
        }

        private sealed class GatedStream(Stream inner, WriteGate gate) : Stream
        {
            public override bool CanRead => inner.CanRead;
            public override bool CanSeek => inner.CanSeek;
            public override bool CanWrite => inner.CanWrite;
            public override long Length => inner.Length;

            public override long Position
            {
                get => inner.Position;
                set => inner.Position = value;
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                gate.Wait();
                inner.Write(buffer, offset, count);
            }

            public override void Flush() => inner.Flush();
            public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
            public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
            public override void SetLength(long value) => inner.SetLength(value);
        }
    }

    private static byte[] MakeSequential(int length)
    {
        var data = new byte[length];
        for (var i = 0; i < length; i++)
            data[i] = (byte)(i % 256);
        return data;
    }

    private string CreateTestFile(byte[] content)
    {
        var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, content);
        return path;
    }

    private static byte[] WithLeadingByte(byte[] original) => [0xAA, .. original];

    private static void AssertStrictlyIncreasingTo(long[] values, long last)
    {
        Assert.NotEmpty(values);
        Assert.True(values[0] > 0);
        for (var i = 1; i < values.Length; i++)
            Assert.True(values[i] > values[i - 1]);
        Assert.Equal(last, values[^1]);
    }

    [Fact]
    public async Task SaveAsync_WhileWritingTheTempFile_KeepsTheBufferReadable()
    {
        var original = MakeSequential(FileLength);
        var expected = WithLeadingByte(original);
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        GatedByteBuffer? gate = null;
        doc.SaveSourceWrapper = s => gate = new GatedByteBuffer(s);

        var save = doc.SaveAsync();

        Assert.False(save.IsCompleted);
        Assert.Equal(expected, doc.Buffer.SliceToArray(0, (int)doc.Buffer.Length));
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
        gate!.OpenAll();
        await save;
        Assert.Equal(expected, await File.ReadAllBytesAsync(path));
        Assert.False(doc.IsModified);
    }

    [Fact]
    public async Task SaveAsAsync_WhileWritingTheTempFile_KeepsTheBufferReadable()
    {
        var original = MakeSequential(FileLength);
        var expected = WithLeadingByte(original);
        var path = CreateTestFile(original);
        var target = Path.Combine(_tempDir, "target.bin");
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        GatedByteBuffer? gate = null;
        doc.SaveSourceWrapper = s => gate = new GatedByteBuffer(s);

        var save = doc.SaveAsAsync(target);

        Assert.False(save.IsCompleted);
        Assert.False(File.Exists(target));
        Assert.Equal(expected, doc.Buffer.SliceToArray(0, (int)doc.Buffer.Length));
        gate!.OpenAll();
        await save;
        Assert.Equal(expected, await File.ReadAllBytesAsync(target));
        Assert.Equal(target, doc.FilePath);
    }

    [Fact]
    public async Task SaveAsAsync_ToTheSamePath_WritesInTheBackground()
    {
        var original = MakeSequential(FileLength);
        var expected = WithLeadingByte(original);
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        GatedByteBuffer? gate = null;
        doc.SaveSourceWrapper = s => gate = new GatedByteBuffer(s);

        var save = doc.SaveAsAsync(path);

        Assert.False(save.IsCompleted);
        Assert.Equal(expected, doc.Buffer.SliceToArray(0, (int)doc.Buffer.Length));
        gate!.OpenAll();
        await save;
        Assert.Equal(expected, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task SaveAsync_ReportsCumulativeBytesUpToTheFileSize()
    {
        var path = CreateTestFile(MakeSequential(FileLength));
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        var progress = new RecordingProgress();

        await doc.SaveAsync(progress);

        AssertStrictlyIncreasingTo(progress.Values, FileLength + 1);
    }

    [Fact]
    public async Task SaveAsAsync_ReportsCumulativeBytesUpToTheFileSize()
    {
        var path = CreateTestFile(MakeSequential(FileLength));
        var target = Path.Combine(_tempDir, "target.bin");
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        var progress = new RecordingProgress();

        await doc.SaveAsAsync(target, progress);

        AssertStrictlyIncreasingTo(progress.Values, FileLength + 1);
    }

    [Fact]
    public void SaveAsync_KeepsTheDocumentUsableWheneverItYields()
    {
        var original = MakeSequential(FileLength);
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        GatedByteBuffer? gate = null;
        doc.SaveSourceWrapper = s => gate = new GatedByteBuffer(s);
        var callbacksWhileUnusable = 0;

        new FreshInstancePumpContext().Run(
            () =>
            {
                var save = doc.SaveAsync();
                gate!.OpenAll();
                return save;
            },
            () =>
            {
                if (!doc.IsUsable)
                    callbacksWhileUnusable++;
            });

        Assert.Equal(0, callbacksWhileUnusable);
        Assert.Equal(WithLeadingByte(original), File.ReadAllBytes(path));
    }

    [Fact]
    public async Task SaveAsync_InPlace_WritesInTheBackgroundAndKeepsTheBufferReadable()
    {
        var original = MakeSequential(FileLength);
        var expected = (byte[])original.Clone();
        expected[0] = 0xFF;
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(0, 0xFF);
        using var gate = new WriteGate();
        doc.InPlaceStreamWrapper = gate.Wrap;

        var save = doc.SaveAsync();

        Assert.True(gate.WaitUntilBlocked());
        Assert.False(save.IsCompleted);
        Assert.True(doc.IsUsable);
        Assert.Equal(expected, doc.Buffer.SliceToArray(0, FileLength));
        gate.Open();
        await save;
        Assert.Equal(expected, await File.ReadAllBytesAsync(path));
        Assert.False(doc.IsModified);
    }

    [Fact]
    public async Task SaveAsync_WhileReplacingTheFile_KeepsTheBufferReadable()
    {
        var original = MakeSequential(FileLength);
        var expected = WithLeadingByte(original);
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        using var gate = new WriteGate();
        doc.MetadataCopier = gate.Block;

        var save = doc.SaveAsync();

        Assert.True(gate.WaitUntilBlocked());
        Assert.False(save.IsCompleted);
        Assert.True(doc.IsUsable);
        Assert.Equal(expected, doc.Buffer.SliceToArray(0, (int)doc.Buffer.Length));
        gate.Open();
        await save;
        Assert.Equal(expected, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task SaveAs_TwoDocumentsToTheSameTarget_NeitherTakesTheOthersContent()
    {
        var target = CreateTestFile([1, 2, 3]);
        using var first = BinaryDocument.CreateNew();
        using var second = BinaryDocument.CreateNew();
        first.InsertBytes(0, [0xAA, 0xAA]);
        second.InsertBytes(0, [0xBB, 0xBB]);
        using var firstGate = new WriteGate();
        using var secondGate = new WriteGate();
        first.MetadataCopier = firstGate.Block;
        second.MetadataCopier = secondGate.Block;

        try
        {
            var firstSave = first.SaveAsAsync(target);
            Assert.True(firstGate.WaitUntilBlocked());
            var secondSave = second.SaveAsAsync(target);
            Assert.True(secondGate.WaitUntilBlocked());

            firstGate.Open();
            await firstSave.WaitAsync(TimeSpan.FromSeconds(10));
            secondGate.Open();
            var secondError = await Record.ExceptionAsync(() => secondSave.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.True(secondError is null or IOException, secondError?.ToString());
        }
        finally
        {
            firstGate.Open();
            secondGate.Open();
        }

        Assert.Equal([0xAA, 0xAA], first.Buffer.SliceToArray(0, (int)first.FileSize));
        Assert.Equal([0xBB, 0xBB], second.Buffer.SliceToArray(0, (int)second.FileSize));
        first.Dispose();
        second.Dispose();
        var saved = await File.ReadAllBytesAsync(target);
        Assert.True(saved is [0xAA, 0xAA] or [0xBB, 0xBB]);
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
    }

    [Fact]
    public async Task SaveAsync_WhenTheTempFileCannotBeCreated_KeepsTheOriginalAndTheDocumentReadable()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        doc.TempPathFactory = _ => Path.Combine(_tempDir, "missing", "blocked.zitmp");
        doc.InsertBytes(50, [0xAA]);

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => doc.SaveAsync());

        var view = doc.Buffer.SliceToArray(0, 101);
        Assert.Equal(0xAA, view[50]);
        Assert.True(doc.IsModified);
        doc.Dispose();
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task SaveAsync_AfterAFailedWrite_CanSaveAgain()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        doc.TempPathFactory = _ => Path.Combine(_tempDir, "missing", "blocked.zitmp");
        doc.InsertBytes(0, [0xAA]);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => doc.SaveAsync());
        Directory.CreateDirectory(Path.Combine(_tempDir, "missing"));

        await doc.SaveAsync();

        Assert.Equal(WithLeadingByte(original), await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public void Save_WritesTheTempFileWithoutReadingTheOriginalMapping()
    {
        var original = MakeSequential(FileLength);
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        doc.SaveSourceWrapper = s =>
        {
            ((MappedByteBuffer)doc.Original).ReleaseMapping();
            return s;
        };

        doc.Save();

        Assert.Equal(WithLeadingByte(original), File.ReadAllBytes(path));
    }

    [Fact]
    public void Save_WhenTheOriginalIsUnmappedAndTheFileShrank_ThrowsWithoutWriting()
    {
        var original = MakeSequential(FileLength);
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        ((MappedByteBuffer)doc.Original).ReleaseMapping();
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Write))
            fs.SetLength(10);

        Assert.Throws<ObjectDisposedException>(doc.Save);

        Assert.Equal(original[..10], File.ReadAllBytes(path));
    }

    [Fact]
    public async Task SaveAsAsync_WritesTheTempFileWithoutReadingTheOriginalMapping()
    {
        var original = MakeSequential(FileLength);
        var path = CreateTestFile(original);
        var target = Path.Combine(_tempDir, "copy.bin");
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        doc.SaveSourceWrapper = s =>
        {
            ((MappedByteBuffer)doc.Original).ReleaseMapping();
            return s;
        };

        await doc.SaveAsAsync(target);

        Assert.Equal(WithLeadingByte(original), await File.ReadAllBytesAsync(target));
    }

    [Fact]
    public async Task SaveAsAsync_EmptyDocument_CreatesAnEmptyFile()
    {
        var target = Path.Combine(_tempDir, "empty.bin");
        using var doc = BinaryDocument.CreateNew();

        await doc.SaveAsAsync(target);

        Assert.Equal(0, new FileInfo(target).Length);
    }

    [Fact]
    public async Task WhileSaving_RejectsChangesAndAnotherSave()
    {
        var original = MakeSequential(FileLength);
        var expected = WithLeadingByte(original);
        var path = CreateTestFile(original);
        var otherPath = Path.Combine(_tempDir, "other.bin");
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        GatedByteBuffer? gate = null;
        doc.SaveSourceWrapper = s => gate = new GatedByteBuffer(s);

        var save = doc.SaveAsync();

        Assert.True(doc.IsSaving);
        Assert.Throws<InvalidOperationException>(() => doc.ExecuteCommand(new WriteByteCommand(doc, 1, 0x22, 1, 1)));
        Assert.Throws<InvalidOperationException>(() => doc.Undo());
        Assert.Throws<InvalidOperationException>(() => doc.Redo());
        Assert.Throws<InvalidOperationException>(() => doc.Save());
        await Assert.ThrowsAsync<InvalidOperationException>(() => doc.SaveAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => doc.SaveAsAsync(otherPath));
        gate!.OpenAll();
        await save;
        Assert.False(doc.IsSaving);
        Assert.Equal(expected, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task WhileSaving_RejectsLowLevelEdits()
    {
        var original = MakeSequential(FileLength);
        var expected = WithLeadingByte(original);
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        var edit = doc.InsertBytes(0, [0xAA]);
        GatedByteBuffer? gate = null;
        doc.SaveSourceWrapper = s => gate = new GatedByteBuffer(s);

        var save = doc.SaveAsync();

        Assert.Throws<InvalidOperationException>(() => doc.WriteByte(1, 0x22));
        Assert.Throws<InvalidOperationException>(() => doc.AppendByte(0x22));
        Assert.Throws<InvalidOperationException>(() => doc.InsertBytes(1, [0x22]));
        Assert.Throws<InvalidOperationException>(() => doc.DeleteBytes(1, 1));
        Assert.Throws<InvalidOperationException>(() => doc.UndoEdit(edit));
        Assert.Throws<InvalidOperationException>(() => doc.RedoEdit(edit));
        gate!.OpenAll();
        await save;
        Assert.Equal(expected, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task IsSaving_IsClearedWhenTheSaveFails()
    {
        var path = CreateTestFile(MakeSequential(100));
        using var doc = BinaryDocument.Open(path);
        doc.TempPathFactory = _ => Path.Combine(_tempDir, "missing", "blocked.zitmp");
        doc.InsertBytes(50, [0xAA]);

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => doc.SaveAsync());

        Assert.False(doc.IsSaving);
        doc.ExecuteCommand(new WriteByteCommand(doc, 1, 0x22, 1, 1));
    }

    [Fact]
    public void IsSaving_IsFalseOutsideASave()
    {
        var path = CreateTestFile(MakeSequential(100));
        using var doc = BinaryDocument.Open(path);
        Assert.False(doc.IsSaving);

        doc.WriteByte(0, 0xFF);
        doc.Save();

        Assert.False(doc.IsSaving);
    }
}
