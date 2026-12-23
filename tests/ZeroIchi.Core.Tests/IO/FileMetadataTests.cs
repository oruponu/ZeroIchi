using System.Text;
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
    private const UnixFileMode Mode0666 =
        Mode0600 | UnixFileMode.GroupRead | UnixFileMode.GroupWrite |
        UnixFileMode.OtherRead | UnixFileMode.OtherWrite;
    private const UnixFileMode SpecialBits =
        UnixFileMode.SetUser | UnixFileMode.SetGroup | UnixFileMode.StickyBit;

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
        if (OperatingSystem.IsWindows()) return;
        File.SetUnixFileMode(_source, Mode0755);
        File.SetUnixFileMode(_destination, Mode0600);

        FileMetadata.Copy(_source, _destination);

        Assert.Equal(Mode0755, File.GetUnixFileMode(_destination));
    }

    [Fact]
    public void Copy_CopiesExtendedAttributes()
    {
        if (OperatingSystem.IsWindows()) return;
        var name = TestExtendedAttributes.Name("test");
        TestExtendedAttributes.Write(_source, name, "tag");

        FileMetadata.Copy(_source, _destination);

        Assert.Equal("tag", TestExtendedAttributes.Read(_destination, name));
    }

    [Fact]
    public void Copy_CopiesEveryExtendedAttribute()
    {
        if (OperatingSystem.IsWindows()) return;
        var first = TestExtendedAttributes.Name("first");
        var second = TestExtendedAttributes.Name("second");
        TestExtendedAttributes.Write(_source, first, "one");
        // ext4 limits the attributes of a file to one 4 KB block
        var large = new string('x', OperatingSystem.IsLinux() ? 3000 : 10000);
        TestExtendedAttributes.Write(_source, second, large);

        FileMetadata.Copy(_source, _destination);

        Assert.Equal("one", TestExtendedAttributes.Read(_destination, first));
        Assert.Equal(large, TestExtendedAttributes.Read(_destination, second));
    }

    [Fact]
    public void Copy_ReadOnlySource_CopiesAttributesAndMode()
    {
        if (OperatingSystem.IsWindows()) return;
        var name = TestExtendedAttributes.Name("test");
        TestExtendedAttributes.Write(_source, name, "tag");
        File.SetUnixFileMode(_source, Mode0444);

        FileMetadata.Copy(_source, _destination);

        Assert.Equal("tag", TestExtendedAttributes.Read(_destination, name));
        Assert.Equal(Mode0444, File.GetUnixFileMode(_destination));
    }

    [Fact]
    public void Copy_OnLinux_DropsSpecialBits()
    {
        if (!OperatingSystem.IsLinux()) return;
        File.SetUnixFileMode(_source, Mode0755 | SpecialBits);

        FileMetadata.Copy(_source, _destination);

        Assert.Equal(Mode0755, File.GetUnixFileMode(_destination));
    }

    // /dev/null belongs to root with mode 0666, so an ordinary user cannot chmod it
    [Fact]
    public void Copy_DestinationAlreadyHasTheMode_DoesNotSetIt()
    {
        if (OperatingSystem.IsWindows()) return;
        File.SetUnixFileMode(_source, Mode0666);

        var exception = Record.Exception(() => FileMetadata.Copy(_source, "/dev/null"));

        Assert.Null(exception);
    }

    [Fact]
    public void Copy_WithoutAttributes_Succeeds()
    {
        if (OperatingSystem.IsWindows()) return;

        var exception = Record.Exception(() => FileMetadata.Copy(_source, _destination));

        Assert.Null(exception);
    }

    [Fact]
    public void Copy_MissingSource_ThrowsIOException()
    {
        if (OperatingSystem.IsWindows()) return;

        Assert.ThrowsAny<IOException>(() => FileMetadata.Copy(Path.Combine(_tempDir, "missing.bin"), _destination));
    }

    [Fact]
    public void Copy_OnWindows_DoesNothing()
    {
        if (!OperatingSystem.IsWindows()) return;
        var missing = Path.Combine(_tempDir, "missing.bin");

        var exception = Record.Exception(() => FileMetadata.Copy(missing, missing));

        Assert.Null(exception);
    }

    [Theory]
    [InlineData(45, false, true)]
    [InlineData(102, false, true)]
    [InlineData(95, false, false)]
    [InlineData(13, false, false)]
    [InlineData(1, false, false)]
    [InlineData(95, true, true)]
    [InlineData(45, true, false)]
    [InlineData(13, true, false)]
    [InlineData(1, true, false)]
    public void IsUnsupportedError_ClassifiesErrnoPerPlatform(int errno, bool isLinux, bool expected)
    {
        Assert.Equal(expected, FileMetadata.IsUnsupportedError(errno, isLinux));
    }

    [Fact]
    public void ModeToCopy_OnLinux_KeepsOnlyPermissionBits()
    {
        Assert.Equal(Mode0755, FileMetadata.ModeToCopy(Mode0755 | SpecialBits, isLinux: true));
    }

    [Fact]
    public void ModeToCopy_OnMacOS_KeepsEveryBit()
    {
        var mode = Mode0755 | UnixFileMode.SetUser;

        Assert.Equal(mode, FileMetadata.ModeToCopy(mode, isLinux: false));
    }

    [Theory]
    [InlineData("user.zeroichi", true, true)]
    [InlineData("security.selinux", true, false)]
    [InlineData("system.posix_acl_access", true, false)]
    [InlineData("trusted.x", true, false)]
    [InlineData("com.apple.quarantine", false, true)]
    public void ShouldCopyAttribute_SelectsPerPlatform(string name, bool isLinux, bool expected)
    {
        Assert.Equal(expected, FileMetadata.ShouldCopyAttribute(Encoding.UTF8.GetBytes(name), isLinux));
    }
}
