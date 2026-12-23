using ZeroIchi.Models;
using ZeroIchi.Models.IO;
using ZeroIchi.Tests.IO;

namespace ZeroIchi.Tests;

public sealed class BinaryDocumentMetadataTests : IDisposable
{
    private const UnixFileMode Mode0755 =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
        UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
    private const UnixFileMode Mode0700 = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private static readonly byte[] Original = [0, 1, 2, 3, 4, 5, 6, 7];
    private static readonly byte[] Inserted = [0xAA, .. Original];

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));
    private readonly string _filePath;
    private readonly string _destination;

    public BinaryDocumentMetadataTests()
    {
        Directory.CreateDirectory(_tempDir);
        _filePath = Path.Combine(_tempDir, "test.bin");
        _destination = Path.Combine(_tempDir, "dest.bin");
        File.WriteAllBytes(_filePath, Original);
    }

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    [Fact]
    public void InsertSave_KeepsModeAndExtendedAttributes()
    {
        if (OperatingSystem.IsWindows()) return;
        var name = TestExtendedAttributes.Name("test");
        TestExtendedAttributes.Write(_filePath, name, "tag");
        File.SetUnixFileMode(_filePath, Mode0755);
        using var doc = BinaryDocument.Open(_filePath);
        doc.InsertBytes(0, [0xAA]);

        doc.Save();

        doc.Dispose();
        Assert.Equal(Inserted, File.ReadAllBytes(_filePath));
        Assert.Equal(Mode0755, File.GetUnixFileMode(_filePath));
        Assert.Equal("tag", TestExtendedAttributes.Read(_filePath, name));
    }

    [Fact]
    public async Task SaveAsOverExisting_KeepsDestinationModeAndAttributes()
    {
        if (OperatingSystem.IsWindows()) return;
        File.WriteAllBytes(_destination, [9, 9]);
        var name = TestExtendedAttributes.Name("test");
        TestExtendedAttributes.Write(_destination, name, "dest");
        File.SetUnixFileMode(_destination, Mode0700);
        File.SetUnixFileMode(_filePath, Mode0755);
        using var doc = BinaryDocument.Open(_filePath);
        doc.InsertBytes(0, [0xAA]);

        await doc.SaveAsAsync(_destination);

        doc.Dispose();
        Assert.Equal(Inserted, await File.ReadAllBytesAsync(_destination));
        Assert.Equal(Mode0700, File.GetUnixFileMode(_destination));
        Assert.Equal("dest", TestExtendedAttributes.Read(_destination, name));
    }

    [Fact]
    public void InsertSave_WhenMetadataCopyFails_LeavesOriginalAndDocumentUsable()
    {
        SetTestMetadata(_filePath);
        using var doc = BinaryDocument.Open(_filePath);
        doc.MetadataCopier = (_, _) => throw new IOException("test");
        doc.InsertBytes(0, [0xAA]);

        Assert.Throws<IOException>(doc.Save);

        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
        Assert.True(doc.IsUsable);
        Assert.True(doc.IsModified);
        Assert.False(doc.IsSaving);
        Assert.Equal(Inserted, doc.Buffer.SliceToArray(0, (int)doc.FileSize));
        Assert.Equal(Original, ReadShared(_filePath));
        AssertTestMetadata(_filePath);

        doc.MetadataCopier = FileMetadata.Copy;
        doc.Save();

        Assert.False(doc.IsModified);
        doc.Dispose();
        Assert.Equal(Inserted, File.ReadAllBytes(_filePath));
    }

    [Fact]
    public async Task SaveAsOverExisting_WhenMetadataCopyFails_LeavesDestinationUntouched()
    {
        File.WriteAllBytes(_destination, [9, 9]);
        SetTestMetadata(_destination);
        using var doc = BinaryDocument.Open(_filePath);
        doc.MetadataCopier = (_, _) => throw new IOException("test");
        doc.InsertBytes(0, [0xAA]);

        await Assert.ThrowsAsync<IOException>(() => doc.SaveAsAsync(_destination));

        Assert.Equal(_filePath, doc.FilePath);
        Assert.True(doc.IsUsable);
        Assert.True(doc.IsModified);
        Assert.False(doc.IsSaving);
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
        Assert.Equal([9, 9], await File.ReadAllBytesAsync(_destination));
        AssertTestMetadata(_destination);
    }

    [Fact]
    public async Task SaveAsNewPath_DoesNotCopyMetadata()
    {
        var copied = false;
        using var doc = BinaryDocument.Open(_filePath);
        doc.MetadataCopier = (_, _) => copied = true;
        doc.InsertBytes(0, [0xAA]);

        await doc.SaveAsAsync(_destination);

        Assert.False(copied);
        doc.Dispose();
        Assert.Equal(Inserted, await File.ReadAllBytesAsync(_destination));
    }

    private static void SetTestMetadata(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        TestExtendedAttributes.Write(path, TestExtendedAttributes.Name("test"), "tag");
        File.SetUnixFileMode(path, Mode0700);
    }

    private static void AssertTestMetadata(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        Assert.Equal(Mode0700, File.GetUnixFileMode(path));
        Assert.Equal("tag", TestExtendedAttributes.Read(path, TestExtendedAttributes.Name("test")));
    }

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
