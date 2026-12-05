using System.Text.RegularExpressions;
using ZeroIchi.Models.FileStructure.Ksy.Model;

namespace ZeroIchi.Tests.Ksy.Model;

public sealed class KsyRepresentationTests
{
    [Theory]
    [InlineData("")]
    [InlineData("plain")]
    [InlineData("a{x}b{y.z}c")]
    [InlineData("a{x\ny}b")]
    [InlineData("a{x\ry}b")]
    [InlineData("a{x\r\ny}b")]
    [InlineData("a{x")]
    [InlineData("{}")]
    [InlineData("{{a}}")]
    [InlineData("}")]
    [InlineData("{a\n}{b}")]
    [InlineData("{a{b\n}c}")]
    [InlineData("{{{\n{a}")]
    public void Parse_FindsThePlaceholdersTheRegexFinds(string template)
    {
        var expected = Regex.Replace(template, @"\{(.*?)\}", m => $"<{m.Groups[1].Value}>");
        var actual = string.Concat(KsyRepresentation.Parse(template)
            .Select(p => p.Path is null ? p.Literal : $"<{string.Join('.', p.Path)}>"));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("{a.b.0:dec,str,sep=|}", new[] { "a", "b", "0" }, true, true, "|")]
    [InlineData("{x}", new[] { "x" }, false, false, ", ")]
    [InlineData("{x:sep=}", new[] { "x" }, false, false, "")]
    [InlineData("{x:,dec,}", new[] { "x" }, true, false, ", ")]
    [InlineData("{x:sep}", new[] { "x" }, false, false, ", ")]
    [InlineData("{x:a:b}", new[] { "x" }, false, false, ", ")]
    [InlineData("{x:sep=a=b}", new[] { "x" }, false, false, "a=b")]
    [InlineData("{x:sep=;,sep=/}", new[] { "x" }, false, false, "/")]
    [InlineData("{}", new[] { "" }, false, false, ", ")]
    public void Parse_ReadsThePathAndTheFormatOfAPlaceholder(
        string template, string[] path, bool dec, bool str, string separator)
    {
        var part = Assert.Single(KsyRepresentation.Parse(template));
        Assert.Equal(path, part.Path);
        Assert.Equal((dec, str, separator), (part.Format.Dec, part.Format.Str, part.Format.Separator));
    }

    [Fact]
    public void Parse_KeepsTextAroundUnmatchedBracesInOnePart()
    {
        var part = Assert.Single(KsyRepresentation.Parse("a{b\nc}d"));
        Assert.Equal(("a{b\nc}d", null), (part.Literal, part.Path));
    }
}
