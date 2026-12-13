using System.Text.RegularExpressions;
using ZeroIchi.Models.IO;

namespace ZeroIchi.Tests.IO;

public sealed class TempFileNameTests
{
    private const string Token = "0123abcd";
    private const string Suffix = ".0123abcd.zitmp";

    private static string FileNameFor(string name) =>
        Path.GetFileName(TempFileName.Create(Path.Combine("dir", name), Token));

    [Fact]
    public void Create_AppendsTheTokenAndExtensionInTheSameFolder()
    {
        var result = TempFileName.Create(Path.Combine("dir", "a.bin"), Token);

        Assert.Equal(Path.Combine("dir", "a.bin.0123abcd.zitmp"), result);
    }

    [Fact]
    public void Create_KeepsANameThatJustFits()
    {
        Assert.Equal(new string('a', 240) + Suffix, FileNameFor(new string('a', 240)));
    }

    [Fact]
    public void Create_TruncatesALongName()
    {
        Assert.Equal(new string('a', 240) + Suffix, FileNameFor(new string('a', 255)));
    }

    [Fact]
    public void Create_CountsUtf8Bytes()
    {
        Assert.Equal(string.Concat(Enumerable.Repeat("あ", 80)) + Suffix, FileNameFor(string.Concat(Enumerable.Repeat("あ", 100))));
    }

    [Fact]
    public void Create_DoesNotSplitASurrogatePair()
    {
        var name = "a" + string.Concat(Enumerable.Repeat("😀", 60));

        Assert.Equal("a" + string.Concat(Enumerable.Repeat("😀", 59)) + Suffix, FileNameFor(name));
    }

    [Fact]
    public void Create_DoesNotSplitACombiningSequence()
    {
        var name = "a" + string.Concat(Enumerable.Repeat("e\u0301", 80));

        Assert.Equal("a" + string.Concat(Enumerable.Repeat("e\u0301", 79)) + Suffix, FileNameFor(name));
    }

    [Fact]
    public void Create_UsesAnEightDigitHexToken()
    {
        var fileName = Path.GetFileName(TempFileName.Create(Path.Combine("dir", "a.bin")));

        Assert.Matches(new Regex(@"^a\.bin\.[0-9a-f]{8}\.zitmp$"), fileName);
    }
}
