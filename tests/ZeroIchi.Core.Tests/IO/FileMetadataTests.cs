using ZeroIchi.Models.IO;

namespace ZeroIchi.Tests.IO;

public sealed class FileMetadataTests : IDisposable
{
    private const UnixFileMode Mode0755 =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
        UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
    private const UnixFileMode Mode0444 = UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode Mode0600 = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));
    private readonly string _source;
    private readonly string _destination;

    public FileMetadataTests()
    {
        Directory.CreateDirectory(_tempDir);
        _source = Path.Combine(_tempDir, "source.bin");
        _destination = Path.Combine(_tempDir, "destination.bin");
        File.WriteAllBytes(_source, [1, 2, 3]);
        File.WriteAllBytes(_destination, [4, 5, 6]);
    }

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    [Fact]
    public void Copy_CopiesUnixMode()
    {
        if (!OperatingSystem.IsMacOS()) return;
        File.SetUnixFileMode(_source, Mode0755);
        File.SetUnixFileMode(_destination, Mode0600);

        FileMetadata.Copy(_source, _destination);

        Assert.Equal(Mode0755, File.GetUnixFileMode(_destination));
    }

    [Fact]
    public void Copy_CopiesExtendedAttributes()
    {
        if (!OperatingSystem.IsMacOS()) return;
        TestExtendedAttributes.Write(_source, "com.zeroichi.test", "tag");

        FileMetadata.Copy(_source, _destination);

        Assert.Equal("tag", TestExtendedAttributes.Read(_destination, "com.zeroichi.test"));
    }

    [Fact]
    public void Copy_CopiesEveryExtendedAttribute()
    {
        if (!OperatingSystem.IsMacOS()) return;
        TestExtendedAttributes.Write(_source, "com.zeroichi.first", "one");
        TestExtendedAttributes.Write(_source, "com.zeroichi.second", new string('x', 10000));

        FileMetadata.Copy(_source, _destination);

        Assert.Equal("one", TestExtendedAttributes.Read(_destination, "com.zeroichi.first"));
        Assert.Equal(new string('x', 10000), TestExtendedAttributes.Read(_destination, "com.zeroichi.second"));
    }

    [Fact]
    public void Copy_ReadOnlySource_CopiesAttributesAndMode()
    {
        if (!OperatingSystem.IsMacOS()) return;
        TestExtendedAttributes.Write(_source, "com.zeroichi.test", "tag");
        File.SetUnixFileMode(_source, Mode0444);

        FileMetadata.Copy(_source, _destination);

        Assert.Equal("tag", TestExtendedAttributes.Read(_destination, "com.zeroichi.test"));
        Assert.Equal(Mode0444, File.GetUnixFileMode(_destination));
    }

    [Fact]
    public void Copy_WithoutAttributes_Succeeds()
    {
        if (!OperatingSystem.IsMacOS()) return;

        var exception = Record.Exception(() => FileMetadata.Copy(_source, _destination));

        Assert.Null(exception);
    }

    [Fact]
    public void Copy_MissingSource_ThrowsIOException()
    {
        if (!OperatingSystem.IsMacOS()) return;

        Assert.ThrowsAny<IOException>(() => FileMetadata.Copy(Path.Combine(_tempDir, "missing.bin"), _destination));
    }

    [Fact]
    public void Copy_OnOtherPlatforms_DoesNothing()
    {
        if (OperatingSystem.IsMacOS()) return;
        var missing = Path.Combine(_tempDir, "missing.bin");

        var exception = Record.Exception(() => FileMetadata.Copy(missing, missing));

        Assert.Null(exception);
    }

    [Theory]
    [InlineData(45, true)]
    [InlineData(102, true)]
    [InlineData(13, false)]
    [InlineData(1, false)]
    public void IsUnsupportedError_ClassifiesErrno(int errno, bool expected)
    {
        Assert.Equal(expected, FileMetadata.IsUnsupportedError(errno));
    }
}
