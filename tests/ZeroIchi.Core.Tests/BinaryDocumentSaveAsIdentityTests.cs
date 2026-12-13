using ZeroIchi.Models;
using ZeroIchi.Models.IO;

namespace ZeroIchi.Tests;

public sealed class BinaryDocumentSaveAsIdentityTests : IDisposable
{
    private static readonly byte[] Original = [0, 1, 2, 3, 4, 5, 6, 7];
    private static readonly byte[] Inserted = [0xAA, .. Original];

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));
    private readonly string _targetPath;

    public BinaryDocumentSaveAsIdentityTests()
    {
        Directory.CreateDirectory(_tempDir);
        _targetPath = Path.Combine(_tempDir, "target.bin");
        File.WriteAllBytes(_targetPath, Original);
    }

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    [Fact]
    public async Task SaveAs_SymlinkToOpenFile_SavesInPlaceAndKeepsLink()
    {
        var link = Path.Combine(_tempDir, "link.bin");
        if (!TestLinks.TryCreateSymbolicLink(link, _targetPath)) return;
        using var doc = BinaryDocument.Open(_targetPath);
        doc.InsertBytes(0, [0xAA]);

        await doc.SaveAsAsync(link);

        Assert.Equal(_targetPath, doc.FilePath);
        doc.Dispose();
        Assert.Equal(Inserted, await File.ReadAllBytesAsync(_targetPath));
        Assert.NotNull(new FileInfo(link).LinkTarget);
    }

    [Fact]
    public async Task SaveAs_HardLinkToOpenFile_SavesInPlace()
    {
        var link = Path.Combine(_tempDir, "hard.bin");
        TestLinks.CreateHardLink(link, _targetPath);
        using var doc = BinaryDocument.Open(_targetPath);
        doc.InsertBytes(0, [0xAA]);

        await doc.SaveAsAsync(link);

        Assert.Equal(_targetPath, doc.FilePath);
        doc.Dispose();
        Assert.Equal(Inserted, await File.ReadAllBytesAsync(_targetPath));
    }

    [Fact]
    public async Task SaveAs_DifferentCase_OnCaseInsensitiveVolume_SavesInPlace()
    {
        var upper = Path.Combine(_tempDir, "TARGET.bin");
        if (!File.Exists(upper)) return;
        using var doc = BinaryDocument.Open(_targetPath);
        doc.InsertBytes(0, [0xAA]);

        await doc.SaveAsAsync(upper);

        Assert.Equal(_targetPath, doc.FilePath);
        doc.Dispose();
        Assert.Single(Directory.GetFiles(_tempDir));
        Assert.Equal(Inserted, await File.ReadAllBytesAsync(_targetPath));
    }

    [Fact]
    public async Task SaveAs_SymlinkToOtherExistingFile_KeepsLinkAndUpdatesLinkTarget()
    {
        var other = Path.Combine(_tempDir, "other.bin");
        var otherLink = Path.Combine(_tempDir, "otherLink.bin");
        File.WriteAllBytes(other, [9, 9]);
        if (!TestLinks.TryCreateSymbolicLink(otherLink, other)) return;
        using var doc = BinaryDocument.Open(_targetPath);
        doc.InsertBytes(0, [0xAA]);

        await doc.SaveAsAsync(otherLink);

        Assert.Equal(Path.GetFullPath(other), doc.FilePath);
        doc.Dispose();
        Assert.NotNull(new FileInfo(otherLink).LinkTarget);
        Assert.Equal(Inserted, await File.ReadAllBytesAsync(other));
        Assert.Equal(Original, await File.ReadAllBytesAsync(_targetPath));
    }

    [Fact]
    public async Task SaveAs_WhenIdentityUnavailable_ThrowsIOExceptionAndLeavesFilesUntouched()
    {
        var dest = Path.Combine(_tempDir, "dest.bin");
        File.WriteAllBytes(dest, [9, 9]);
        using var doc = BinaryDocument.Open(_targetPath);
        doc.FileIdProvider = _ => throw new IOException("test");
        doc.InsertBytes(0, [0xAA]);

        await Assert.ThrowsAsync<IOException>(() => doc.SaveAsAsync(dest));

        Assert.Equal(_targetPath, doc.FilePath);
        Assert.True(doc.IsModified);
        Assert.False(doc.IsSaving);
        Assert.Equal([9, 9], await File.ReadAllBytesAsync(dest));
        Assert.Empty(Directory.GetFiles(_tempDir, "*.zitmp"));
    }

    [Fact]
    public async Task SaveAs_WhenCurrentFileIsMissing_ReplacesExistingFile()
    {
        var dest = Path.Combine(_tempDir, "dest.bin");
        File.WriteAllBytes(dest, [9, 9]);
        using var doc = BinaryDocument.Open(_targetPath);
        doc.FileIdProvider = path => path == _targetPath
            ? throw new FileNotFoundException("test", path)
            : FileIdentity.Get(path);
        doc.InsertBytes(0, [0xAA]);

        await doc.SaveAsAsync(dest);

        Assert.Equal(dest, doc.FilePath);
        doc.Dispose();
        Assert.Equal(Inserted, await File.ReadAllBytesAsync(dest));
    }

    [Fact]
    public async Task SaveAs_WhenDestinationDisappearsBeforeIdentification_SavesToDestination()
    {
        var dest = Path.Combine(_tempDir, "dest.bin");
        File.WriteAllBytes(dest, [9, 9]);
        using var doc = BinaryDocument.Open(_targetPath);
        doc.FileIdProvider = path => path == dest
            ? throw new FileNotFoundException("test", path)
            : FileIdentity.Get(path);
        doc.InsertBytes(0, [0xAA]);

        await doc.SaveAsAsync(dest);

        Assert.Equal(dest, doc.FilePath);
        doc.Dispose();
        Assert.Equal(Inserted, await File.ReadAllBytesAsync(dest));
        Assert.Equal(Original, await File.ReadAllBytesAsync(_targetPath));
    }

    [Fact]
    public async Task SaveAs_BrokenSymlink_CreatesLinkTargetWithoutIdentification()
    {
        var missing = Path.Combine(_tempDir, "missing.bin");
        var link = Path.Combine(_tempDir, "broken.bin");
        if (!TestLinks.TryCreateSymbolicLink(link, missing)) return;
        var requested = new List<string>();
        using var doc = BinaryDocument.Open(_targetPath);
        doc.FileIdProvider = path =>
        {
            requested.Add(path);
            return FileIdentity.Get(path);
        };
        doc.InsertBytes(0, [0xAA]);

        await doc.SaveAsAsync(link);

        Assert.Empty(requested);
        Assert.Equal(Path.GetFullPath(missing), doc.FilePath);
        doc.Dispose();
        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Equal(Inserted, await File.ReadAllBytesAsync(missing));
    }

    [Fact]
    public async Task SaveAs_NewDocumentOverSymlink_WritesThroughLink()
    {
        var link = Path.Combine(_tempDir, "link.bin");
        if (!TestLinks.TryCreateSymbolicLink(link, _targetPath)) return;
        using var doc = BinaryDocument.CreateNew();
        doc.AppendByte(0xBB);

        await doc.SaveAsAsync(link);

        Assert.Equal(Path.GetFullPath(_targetPath), doc.FilePath);
        doc.Dispose();
        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Equal([0xBB], await File.ReadAllBytesAsync(_targetPath));
    }

    [Fact]
    public async Task SaveAs_NewPath_CreatesFile()
    {
        var dest = Path.Combine(_tempDir, "new.bin");
        var requested = new List<string>();
        using var doc = BinaryDocument.Open(_targetPath);
        doc.FileIdProvider = path =>
        {
            requested.Add(path);
            return FileIdentity.Get(path);
        };
        doc.InsertBytes(0, [0xAA]);

        await doc.SaveAsAsync(dest);

        Assert.Equal(dest, doc.FilePath);
        Assert.DoesNotContain(dest, requested);
        doc.Dispose();
        Assert.Equal(Inserted, await File.ReadAllBytesAsync(dest));
        Assert.Equal(Original, await File.ReadAllBytesAsync(_targetPath));
    }
}
