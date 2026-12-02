using ZeroIchi.Models;
using ZeroIchi.Models.IO;

namespace ZeroIchi.Tests.IO;

public sealed class FileIdentityTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));
    private readonly string _pathA;
    private readonly string _pathB;

    public FileIdentityTests()
    {
        Directory.CreateDirectory(_tempDir);
        _pathA = Path.Combine(_tempDir, "a.bin");
        _pathB = Path.Combine(_tempDir, "b.bin");
        File.WriteAllBytes(_pathA, [1, 2, 3]);
        File.WriteAllBytes(_pathB, [1, 2, 3]);
    }

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    [Fact]
    public void SamePath_ReturnsSameId()
    {
        Assert.Equal(FileIdentity.Get(_pathA), FileIdentity.Get(_pathA));
    }

    [Fact]
    public void DifferentFiles_ReturnDifferentIds()
    {
        Assert.NotEqual(FileIdentity.Get(_pathA), FileIdentity.Get(_pathB));
    }

    [Fact]
    public void Symlink_ReturnsTargetId()
    {
        var link = Path.Combine(_tempDir, "link.bin");
        if (!TestLinks.TryCreateSymbolicLink(link, _pathA)) return;

        Assert.Equal(FileIdentity.Get(_pathA), FileIdentity.Get(link));
    }

    [Fact]
    public void HardLink_ReturnsSameId()
    {
        var link = Path.Combine(_tempDir, "hard.bin");
        TestLinks.CreateHardLink(link, _pathA);

        Assert.Equal(FileIdentity.Get(_pathA), FileIdentity.Get(link));
    }

    [Fact]
    public void DifferentCase_OnCaseInsensitiveVolume_ReturnsSameId()
    {
        var path = Path.Combine(_tempDir, "case.bin");
        var upper = Path.Combine(_tempDir, "CASE.bin");
        File.WriteAllBytes(path, [1]);
        if (!File.Exists(upper)) return;

        Assert.Equal(FileIdentity.Get(path), FileIdentity.Get(upper));
    }

    [Fact]
    public void MissingFile_ThrowsFileNotFound()
    {
        Assert.Throws<FileNotFoundException>(() => FileIdentity.Get(Path.Combine(_tempDir, "missing.bin")));
    }

    [Fact]
    public void LongPath_CanBeIdentified()
    {
        var directory = _tempDir;
        while (directory.Length < 300)
            directory = Path.Combine(directory, new string('d', 50));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "long.bin");
        File.WriteAllBytes(path, [1]);

        var id = FileIdentity.Get(path);

        Assert.Equal(id, FileIdentity.Get(path));
        Assert.NotEqual(FileIdentity.Get(_pathA), id);
    }

    [Fact]
    public void Create_ZeroIndex_ThrowsIOException()
    {
        Assert.Throws<IOException>(() => FileIdentity.Create("a.bin", 1, UInt128.Zero));
    }

    [Fact]
    public void Create_NonZeroIndex_ReturnsId()
    {
        var index = new UInt128(2, 3);

        Assert.Equal(new FileId(1, index), FileIdentity.Create("a.bin", 1, index));
    }

    [Fact]
    public void CallNative_EntryPointNotFound_ThrowsIOException()
    {
        var inner = new EntryPointNotFoundException("stat");

        var exception = Assert.Throws<IOException>(() => FileIdentity.CallNative("a.bin", () => throw inner));

        Assert.Same(inner, exception.InnerException);
    }

    [Fact]
    public void CallNative_DllNotFound_ThrowsIOException()
    {
        var inner = new DllNotFoundException("libc");

        var exception = Assert.Throws<IOException>(() => FileIdentity.CallNative("a.bin", () => throw inner));

        Assert.Same(inner, exception.InnerException);
    }

    [Fact]
    public void CallNative_Success_ReturnsResult()
    {
        Assert.Equal(7, FileIdentity.CallNative("a.bin", () => 7));
    }

    [Fact]
    public void OpenMappedFile_CanBeIdentified()
    {
        using var doc = BinaryDocument.Open(_pathA);

        var exception = Record.Exception(() => FileIdentity.Get(_pathA));

        Assert.Null(exception);
    }
}
