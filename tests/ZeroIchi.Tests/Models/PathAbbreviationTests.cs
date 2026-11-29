using ZeroIchi.Models;

namespace ZeroIchi.Tests.Models;

public sealed class PathAbbreviationTests
{
    [Fact]
    public void Shorten_ShortPath_IsUnchanged()
    {
        Assert.Equal(@"C:\data\a.bin", PathAbbreviation.Shorten(@"C:\data\a.bin", 50));
    }

    [Fact]
    public void Shorten_LongPath_KeepsTheFirstFolderAndAsManyTrailingFoldersAsFit()
    {
        var path = @"C:\Users\takumi\AppData\Local\Temp\claude\1d970eae2333a581\591fa7fe-6701-4a21-b490-9b14bea54625\scratchpad\gui\my_sample.bin";

        Assert.Equal(@"C:\Users\…\scratchpad\gui\my_sample.bin", PathAbbreviation.Shorten(path, 50));
    }

    [Fact]
    public void Shorten_FileNameAloneTooLong_KeepsTheRootAndTheFileName()
    {
        var name = new string('x', 60) + ".bin";

        Assert.Equal($@"C:\…\{name}", PathAbbreviation.Shorten($@"C:\Users\takumi\{name}", 50));
    }

    [Fact]
    public void Shorten_LongFolderNameAfterTheFirst_KeepsTheFileName()
    {
        var folder = new string('d', 60);

        Assert.Equal(@"C:\Users\…\a.bin", PathAbbreviation.Shorten($@"C:\Users\{folder}\a.bin", 50));
    }

    [Fact]
    public void Shorten_UncPath_KeepsTheShare()
    {
        var path = @"\\server\share\projects\2026\very-long-folder-name-for-testing\nested\a.bin";

        Assert.Equal(@"\\server\share\projects\…\nested\a.bin", PathAbbreviation.Shorten(path, 40));
    }
}
