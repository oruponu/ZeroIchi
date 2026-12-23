using ZeroIchi.Models;

namespace ZeroIchi.Tests;

public sealed class BinaryDocumentSaveTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public BinaryDocumentSaveTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private string CreateTestFile(byte[] content)
    {
        var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, content);
        return path;
    }

    private static byte[] MakeSequential(int length)
    {
        var data = new byte[length];
        for (var i = 0; i < length; i++)
            data[i] = (byte)(i % 256);
        return data;
    }

    [Fact]
    public async Task Save_WriteByte_OnlyModifiedBytesChange()
    {
        var original = MakeSequential(256);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(0, 0xFF);
        doc.WriteByte(100, 0xAA);
        doc.WriteByte(255, 0xBB);
        doc.Save();
        doc.Dispose();

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(256, saved.Length);
        Assert.Equal(0xFF, saved[0]);
        Assert.Equal(0xAA, saved[100]);
        Assert.Equal(0xBB, saved[255]);

        for (var i = 1; i < 100; i++)
            Assert.Equal(original[i], saved[i]);
    }

    [Fact]
    public async Task Save_InsertBytes_FileGrowsCorrectly()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(50, [0xDE, 0xAD, 0xBE, 0xEF]);
        doc.Save();
        doc.Dispose();

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(104, saved.Length);

        for (var i = 0; i < 50; i++)
            Assert.Equal(original[i], saved[i]);

        Assert.Equal([0xDE, 0xAD, 0xBE, 0xEF], saved[50..54]);

        // The second half is shifted 4 bytes toward the end
        for (var i = 50; i < 100; i++)
            Assert.Equal(original[i], saved[i + 4]);
    }

    [Fact]
    public async Task Save_InsertAtBeginning()
    {
        var original = MakeSequential(50);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA, 0xBB]);
        doc.Save();
        doc.Dispose();

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(52, saved.Length);
        Assert.Equal(0xAA, saved[0]);
        Assert.Equal(0xBB, saved[1]);
        for (var i = 0; i < 50; i++)
            Assert.Equal(original[i], saved[i + 2]);
    }

    [Fact]
    public async Task Save_AppendByte()
    {
        var original = MakeSequential(10);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.AppendByte(0xFF);
        doc.Save();
        doc.Dispose();

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(11, saved.Length);
        for (var i = 0; i < 10; i++)
            Assert.Equal(original[i], saved[i]);
        Assert.Equal(0xFF, saved[10]);
    }

    [Fact]
    public async Task Save_DeleteBytes_FileShrinks()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.DeleteBytes(20, 10);
        doc.Save();
        doc.Dispose();

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(90, saved.Length);

        for (var i = 0; i < 20; i++)
            Assert.Equal(original[i], saved[i]);
        for (var i = 30; i < 100; i++)
            Assert.Equal(original[i], saved[i - 10]);
    }

    [Fact]
    public async Task Save_DeleteFromEnd()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.DeleteBytes(90, 10);
        doc.Save();
        doc.Dispose();

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(90, saved.Length);
        for (var i = 0; i < 90; i++)
            Assert.Equal(original[i], saved[i]);
    }

    [Fact]
    public async Task Save_DeleteOnly_IsModifiedTrue()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.DeleteBytes(0, 50);

        Assert.True(doc.IsModified);
        doc.Save();
        doc.Dispose();

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(50, saved.Length);
        for (var i = 0; i < 50; i++)
            Assert.Equal(original[i + 50], saved[i]);
    }

    [Fact]
    public async Task Save_InsertAndDelete_MixedShift()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(20, [0xAA, 0xBB, 0xCC]);
        doc.DeleteBytes(60, 10);
        doc.Save();
        doc.Dispose();

        // 100 + 3 - 10 = 93
        var expected = new byte[93];
        Array.Copy(original, 0, expected, 0, 20);
        expected[20] = 0xAA;
        expected[21] = 0xBB;
        expected[22] = 0xCC;
        Array.Copy(original, 20, expected, 23, 37);
        Array.Copy(original, 67, expected, 60, 33);

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(expected, saved);
    }

    [Fact]
    public async Task Save_DeleteThenInsert_MixedShift()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.DeleteBytes(10, 20);
        doc.InsertBytes(50, [0x11, 0x22, 0x33, 0x44, 0x55]);
        doc.Save();
        doc.Dispose();

        var expected = new byte[100 - 20 + 5];
        Array.Copy(original, 0, expected, 0, 10);
        Array.Copy(original, 30, expected, 10, 40);
        expected[50] = 0x11;
        expected[51] = 0x22;
        expected[52] = 0x33;
        expected[53] = 0x44;
        expected[54] = 0x55;
        Array.Copy(original, 70, expected, 55, 30);

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(expected, saved);
    }

    [Fact]
    public async Task Save_WriteByteOnly_SkipsJournal()
    {
        var path = CreateTestFile(MakeSequential(50));
        var journalPath = path + ".journal";

        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(0, 0xFF);
        doc.Save();
        doc.Dispose();

        Assert.False(File.Exists(journalPath));
    }

    [Fact]
    public async Task Save_TempFileBlocked_KeepsDocumentAndFileIntact()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        doc.TempPathFactory = _ => Path.Combine(_tempDir, "missing", "blocked.zitmp");
        doc.InsertBytes(50, [0xAA]);

        Assert.Throws<DirectoryNotFoundException>(() => doc.Save());

        var view = new byte[101];
        doc.Buffer.ReadBytes(0, view, 0, 101);
        Assert.Equal(0xAA, view[50]);

        doc.Dispose();
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Save_DeleteAtEnd_WhenWritingFails_KeepsDocumentAndFileIntact()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);
        using var doc = BinaryDocument.Open(path);
        doc.TempPathFactory = _ => Path.Combine(_tempDir, "missing", "blocked.zitmp");
        doc.WriteByte(0, 0xAA);
        doc.DeleteBytes(90, 10);

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => doc.SaveAsync());

        Assert.True(doc.IsUsable);
        Assert.True(doc.IsModified);
        var view = new byte[90];
        doc.Buffer.ReadBytes(0, view, 0, 90);
        Assert.Equal([0xAA, .. original[1..90]], view);
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Save_ReplaceBlocked_RestoresMappingAndKeepsFileIntact()
    {
        // Windows-only: Unix allows replacing a file that another handle has open.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var original = MakeSequential(100);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(50, [0xAA]);

        using (var blocker = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Assert.Throws<IOException>(() => doc.Save());
        }

        var view = new byte[101];
        doc.Buffer.ReadBytes(0, view, 0, 101);
        Assert.Equal(0xAA, view[50]);
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));

        doc.Dispose();
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Save_ReplaceBlockedBriefly_SavesAfterRetry()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(50, [0xAA]);
        using var blocker = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        doc.ReplaceRetrying = blocker.Dispose;

        doc.Save();
        doc.Dispose();

        byte[] expected = [.. original[..50], 0xAA, .. original[50..]];
        Assert.Equal(expected, await File.ReadAllBytesAsync(path));
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
    }

    [Fact]
    public async Task Save_InPlaceBlocked_RestoresMappingAndKeepsFileIntact()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(50, 0xAA);

        using (var blocker = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Throws<IOException>(() => doc.Save());
        }

        Assert.Equal(original[10], doc.Buffer.ReadByte(10));
        Assert.Equal(0xAA, doc.Buffer.ReadByte(50));

        doc.Dispose();
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Save_FileTruncatedExternallyWithShift_ThrowsAndKeepsFile()
    {
        // Unix-only: Windows does not let another program resize a file the document has open.
        if (OperatingSystem.IsWindows()) return;

        var original = MakeSequential(8);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        TestFiles.ResizeFromAnotherHandle(path, 4);

        await Assert.ThrowsAsync<IOException>(() => doc.SaveAsync());

        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
        Assert.Equal(original[..4], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Save_FileTruncatedExternallyInPlace_ThrowsAndKeepsFile()
    {
        // Unix-only: Windows does not let another program resize a file the document has open.
        if (OperatingSystem.IsWindows()) return;

        var original = MakeSequential(8);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(6, 0xAA);
        TestFiles.ResizeFromAnotherHandle(path, 4);

        await Assert.ThrowsAsync<IOException>(() => doc.SaveAsync());

        Assert.Equal(original[..4], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Save_FileExtendedExternallyInPlace_ThrowsAndKeepsFile()
    {
        // Unix-only: Windows does not let another program resize a file the document has open.
        if (OperatingSystem.IsWindows()) return;

        var original = MakeSequential(8);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(6, 0xAA);
        TestFiles.ResizeFromAnotherHandle(path, 12);

        await Assert.ThrowsAsync<IOException>(() => doc.SaveAsync());

        Assert.Equal([.. original, 0, 0, 0, 0], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public void Open_LeavesAnUnrelatedTempNamedFile()
    {
        var path = CreateTestFile(MakeSequential(10));
        File.WriteAllBytes(path + ".zitmp", [1, 2, 3]);

        BinaryDocument.Open(path).Dispose();

        Assert.Equal([1, 2, 3], File.ReadAllBytes(path + ".zitmp"));
    }

    [Fact]
    public void Open_WithoutTheFile_DoesNotRenameATempNamedFile()
    {
        var path = Path.Combine(_tempDir, "main.bin");
        File.WriteAllBytes(path + ".zitmp", [1, 2, 3]);

        Assert.Throws<FileNotFoundException>(() => BinaryDocument.Open(path));

        Assert.False(File.Exists(path));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(path + ".zitmp"));
    }

    [Fact]
    public void Save_WithShift_LeavesNoTempOrJournalFile()
    {
        var path = CreateTestFile(MakeSequential(50));

        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(10, [0xAA]);
        doc.Save();
        doc.Dispose();

        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
        Assert.False(File.Exists(path + ".journal"));
    }

    [Fact]
    public void Save_WithShift_LeavesAnUnrelatedTempNamedFile()
    {
        var original = MakeSequential(10);
        var path = CreateTestFile(original);
        File.WriteAllBytes(path + ".zitmp", [7, 7]);

        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        doc.Save();
        doc.Dispose();

        Assert.Equal([7, 7], File.ReadAllBytes(path + ".zitmp"));
        Assert.Equal([0xAA, .. original], File.ReadAllBytes(path));
    }

    [Fact]
    public async Task SaveAs_ToANewFile_LeavesAnUnrelatedTempNamedFile()
    {
        var original = MakeSequential(10);
        var sourcePath = CreateTestFile(original);
        var target = Path.Combine(_tempDir, "target.bin");
        File.WriteAllBytes(target + ".zitmp", [7, 7]);

        using var doc = BinaryDocument.Open(sourcePath);
        doc.InsertBytes(0, [0xAA]);
        await doc.SaveAsAsync(target);
        doc.Dispose();

        Assert.Equal([7, 7], await File.ReadAllBytesAsync(target + ".zitmp"));
        Assert.Equal([0xAA, .. original], await File.ReadAllBytesAsync(target));
    }

    [Fact]
    public void Save_WhenTheTempNameIsTaken_PicksAnotherName()
    {
        var original = MakeSequential(10);
        var path = CreateTestFile(original);
        var taken = Path.Combine(_tempDir, "taken.zitmp");
        File.WriteAllBytes(taken, [7, 7]);
        var calls = 0;

        using var doc = BinaryDocument.Open(path);
        doc.TempPathFactory = _ => ++calls == 1 ? taken : Path.Combine(_tempDir, "second.zitmp");
        doc.InsertBytes(0, [0xAA]);
        doc.Save();
        doc.Dispose();

        Assert.Equal([0xAA, .. original], File.ReadAllBytes(path));
        Assert.Equal([7, 7], File.ReadAllBytes(taken));
        Assert.Equal(2, calls);
    }

    [Fact]
    public void Save_WhenEveryTempNameIsTaken_FailsWithoutDeletingIt()
    {
        var original = MakeSequential(10);
        var path = CreateTestFile(original);
        var taken = Path.Combine(_tempDir, "taken.zitmp");
        File.WriteAllBytes(taken, [7, 7]);

        var calls = 0;
        using var doc = BinaryDocument.Open(path);
        doc.TempPathFactory = _ =>
        {
            calls++;
            return taken;
        };
        doc.InsertBytes(0, [0xAA]);

        Assert.Throws<IOException>(doc.Save);

        Assert.Equal(8, calls);
        Assert.Equal([7, 7], File.ReadAllBytes(taken));
        Assert.Equal([0xAA, .. original], doc.Buffer.SliceToArray(0, (int)doc.FileSize));
        doc.Dispose();
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public void Save_WithALongFileName_Succeeds()
    {
        var original = MakeSequential(10);
        var path = Path.Combine(_tempDir, new string('a', 250));
        File.WriteAllBytes(path, original);

        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        doc.Save();
        doc.Dispose();

        Assert.Equal([0xAA, .. original], File.ReadAllBytes(path));
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
    }

    [Fact]
    public async Task SaveAs_ToALongFileName_Succeeds()
    {
        var original = MakeSequential(10);
        var sourcePath = CreateTestFile(original);
        var target = Path.Combine(_tempDir, new string('a', 250));

        using var doc = BinaryDocument.Open(sourcePath);
        doc.InsertBytes(0, [0xAA]);
        await doc.SaveAsAsync(target);
        doc.Dispose();

        Assert.Equal([0xAA, .. original], await File.ReadAllBytesAsync(target));
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
    }

    [Fact]
    public void Save_WhenTheFileNameIsLostDuringTheReplace_MovesTheTempFileIntoPlace()
    {
        var original = MakeSequential(10);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.MetadataCopier = (file, _) => File.Delete(file);
        doc.InsertBytes(0, [0xAA]);
        doc.Save();
        doc.Dispose();

        Assert.Equal([0xAA, .. original], File.ReadAllBytes(path));
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
    }

    [Fact]
    public async Task Save_NoChangeNoJournal()
    {
        var path = CreateTestFile(MakeSequential(50));
        var journalPath = path + ".journal";

        using var doc = BinaryDocument.Open(path);
        doc.Save();
        doc.Dispose();

        Assert.False(File.Exists(journalPath));
    }

    [Fact]
    public async Task Save_LargeFile_WriteByte()
    {
        const int size = 1_000_000;
        var original = MakeSequential(size);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(0, 0xFF);
        doc.WriteByte(size / 2, 0xAA);
        doc.WriteByte(size - 1, 0xBB);
        doc.Save();
        doc.Dispose();

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(size, saved.Length);
        Assert.Equal(0xFF, saved[0]);
        Assert.Equal(0xAA, saved[size / 2]);
        Assert.Equal(0xBB, saved[size - 1]);
    }

    [Fact]
    public async Task Save_LargeFile_InsertAndDelete()
    {
        const int size = 500_000;
        var original = MakeSequential(size);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        var insertData = new byte[1000];
        Array.Fill(insertData, (byte)0xCC);
        doc.InsertBytes(100_000, insertData);
        doc.DeleteBytes(300_000, 2000);
        doc.Save();
        doc.Dispose();

        var expected = new byte[size + 1000 - 2000];
        Array.Copy(original, 0, expected, 0, 100_000);
        expected.AsSpan(100_000, 1000).Fill(0xCC);
        Array.Copy(original, 100_000, expected, 101_000, 199_000);
        Array.Copy(original, 301_000, expected, 300_000, 199_000);

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(expected, saved);
    }

    [Fact]
    public async Task Save_MultipleSavesInSequence()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);

        using (var doc = BinaryDocument.Open(path))
        {
            doc.WriteByte(0, 0x11);
            doc.Save();
        }

        using (var doc = BinaryDocument.Open(path))
        {
            doc.WriteByte(1, 0x22);
            doc.Save();
        }

        using (var doc = BinaryDocument.Open(path))
        {
            doc.InsertBytes(50, [0xAA, 0xBB]);
            doc.Save();
        }

        var saved = await File.ReadAllBytesAsync(path);
        Assert.Equal(102, saved.Length);
        Assert.Equal(0x11, saved[0]);
        Assert.Equal(0x22, saved[1]);
        Assert.Equal(0xAA, saved[50]);
        Assert.Equal(0xBB, saved[51]);
    }

    [Fact]
    public async Task SaveAs_OverwriteExistingFile_ReplacesContentAndLeavesNoTemp()
    {
        var original = MakeSequential(100);
        var sourcePath = CreateTestFile(original);
        var targetPath = CreateTestFile([9, 9, 9]);

        using var doc = BinaryDocument.Open(sourcePath);
        doc.InsertBytes(50, [0xAA]);
        await doc.SaveAsAsync(targetPath);

        Assert.Equal(targetPath, doc.FilePath);
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
        doc.Dispose();

        byte[] expected = [.. original[..50], 0xAA, .. original[50..]];
        Assert.Equal(expected, await File.ReadAllBytesAsync(targetPath));
        Assert.Equal(original, await File.ReadAllBytesAsync(sourcePath));
    }

    [Fact]
    public async Task SaveAs_SameFileWithDifferentCase_SavesInPlace()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);
        if (!File.Exists(path.ToUpperInvariant())) return;

        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(10, 0xAA);
        await doc.SaveAsAsync(path.ToUpperInvariant());

        Assert.False(doc.IsModified);
        doc.Dispose();

        var expected = (byte[])original.Clone();
        expected[10] = 0xAA;
        Assert.Equal(expected, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task SaveAs_SameFileUnmodified_DoesNothing()
    {
        var original = MakeSequential(100);
        var path = CreateTestFile(original);

        using var doc = BinaryDocument.Open(path);
        await doc.SaveAsAsync(path);

        Assert.Equal(path, doc.FilePath);
        doc.Dispose();
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task SaveAs_TempFileBlocked_KeepsDocumentAndTargetIntact()
    {
        var original = MakeSequential(100);
        var sourcePath = CreateTestFile(original);
        byte[] targetContent = [9, 9, 9];
        var targetPath = CreateTestFile(targetContent);
        using var doc = BinaryDocument.Open(sourcePath);
        doc.TempPathFactory = _ => Path.Combine(_tempDir, "missing", "blocked.zitmp");
        doc.InsertBytes(50, [0xAA]);

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => doc.SaveAsAsync(targetPath));

        Assert.Equal(sourcePath, doc.FilePath);
        Assert.Equal(0xAA, doc.Buffer.ReadByte(50));
        Assert.Equal(original[99], doc.Buffer.ReadByte(100));
        doc.Dispose();
        Assert.Equal(targetContent, await File.ReadAllBytesAsync(targetPath));
    }

    [Fact]
    public async Task SaveAs_ReplaceBlocked_KeepsDocumentAndTargetIntact()
    {
        // Windows-only: Unix allows replacing a file that another handle has open.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var original = MakeSequential(100);
        var sourcePath = CreateTestFile(original);
        byte[] targetContent = [9, 9, 9];
        var targetPath = CreateTestFile(targetContent);

        using var doc = BinaryDocument.Open(sourcePath);
        doc.InsertBytes(50, [0xAA]);

        using (new FileStream(targetPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            await Assert.ThrowsAsync<IOException>(() => doc.SaveAsAsync(targetPath));
        }

        Assert.Equal(sourcePath, doc.FilePath);
        Assert.Equal(0xAA, doc.Buffer.ReadByte(50));
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
        doc.Dispose();
        Assert.Equal(targetContent, await File.ReadAllBytesAsync(targetPath));
    }

    [Fact]
    public async Task SaveAs_ReplaceBlockedBriefly_SavesAfterRetry()
    {
        var original = MakeSequential(100);
        var sourcePath = CreateTestFile(original);
        var targetPath = CreateTestFile([9, 9, 9]);

        using var doc = BinaryDocument.Open(sourcePath);
        doc.InsertBytes(50, [0xAA]);
        using var blocker = new FileStream(targetPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        doc.ReplaceRetrying = blocker.Dispose;

        await doc.SaveAsAsync(targetPath);
        doc.Dispose();

        byte[] expected = [.. original[..50], 0xAA, .. original[50..]];
        Assert.Equal(expected, await File.ReadAllBytesAsync(targetPath));
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
    }

    [Fact]
    public async Task SaveAs_TargetDirectoryMissing_ThrowsAndKeepsDocument()
    {
        var path = CreateTestFile(MakeSequential(10));
        var targetPath = Path.Combine(_tempDir, "missing", "target.bin");

        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(0, 0xAA);

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => doc.SaveAsAsync(targetPath));

        Assert.Equal(path, doc.FilePath);
        Assert.Equal(0xAA, doc.Buffer.ReadByte(0));
        doc.Dispose();
    }

    [Fact]
    public async Task SaveAs_SourceTruncatedExternally_ThrowsAndCreatesNoTarget()
    {
        // Unix-only: Windows does not let another program resize a file the document has open.
        if (OperatingSystem.IsWindows()) return;

        var path = CreateTestFile(MakeSequential(8));
        var targetPath = Path.Combine(_tempDir, "target.bin");

        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(0, 0xAA);
        TestFiles.ResizeFromAnotherHandle(path, 4);

        await Assert.ThrowsAsync<IOException>(() => doc.SaveAsAsync(targetPath));

        Assert.False(File.Exists(targetPath));
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
        Assert.Equal(path, doc.FilePath);
    }
}
