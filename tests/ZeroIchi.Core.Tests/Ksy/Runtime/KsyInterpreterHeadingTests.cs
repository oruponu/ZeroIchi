using System.Text;
using ZeroIchi.Models.FileStructure;
using static ZeroIchi.Tests.Ksy.Runtime.KsyTestRunner;

namespace ZeroIchi.Tests.Ksy.Runtime;

public class KsyInterpreterHeadingTests
{
    private static string ItemsYaml(string representation) => $$"""
        meta:
          id: t
          encoding: ASCII
        seq:
          - id: items
            type: item
            repeat: eos
        types:
          item:
            -webide-representation: '{{representation}}'
            seq:
              - id: tag
                type: str
                size: 4
              - id: kind
                type: u1
                enum: kind
              - id: n
                type: u1
        enums:
          kind:
            1: one
        """;

    [Theory]
    [InlineData("{tag}", "fmt \u0001\u0005", "fmt", "")]
    [InlineData("{tag} [{n:dec}b]: {kind}", "fmt \u0001\u0005", "fmt", "[5b]: one")]
    [InlineData("{tag}: {n:dec}", "fmt \u0001\u0005", "fmt", "5")]
    [InlineData("{kind}", "fmt \u0001\u0005", "one", "")]
    [InlineData("{kind}", "fmt \u0002\u0005", "0x2", "")]
    [InlineData("{missing} {kind}", "fmt \u0001\u0005", "one", "")]
    [InlineData("{n:dec}", "fmt \u0001\u0005", null, "5")]
    [InlineData("rgb({tag})", "fmt \u0001\u0005", null, "rgb(fmt )")]
    [InlineData("{tag}", "    \u0001\u0005", null, "")]
    [InlineData("{tag}", "a\u0001bc\u0001\u0005", null, "a\u0001bc")]
    public void Heading_IsTheFirstTextOfTheSummary(string representation, string data, string? heading, string detail)
    {
        var item = Node(Parse(ItemsYaml(representation), Encoding.ASCII.GetBytes(data)), "items/items[0]");

        Assert.Equal((heading, detail), (item.Heading, item.Detail));
    }

    [Fact]
    public void Heading_AcceptsBytesShownAsText()
    {
        const string yaml = """
            meta:
              id: t
            seq:
              - id: items
                type: item
                repeat: eos
            types:
              item:
                -webide-representation: '{tag:str} {tag}'
                seq:
                  - id: tag
                    size: 2
            """;

        var item = Node(Parse(yaml, "ab"u8.ToArray()), "items/items[0]");

        Assert.Equal(("\"ab\"", "61 62"), (item.Heading, item.Detail));
    }

    [Fact]
    public void Heading_IsNullOutsideAList()
    {
        const string yaml = """
            meta:
              id: t
              encoding: ASCII
            seq:
              - id: only
                type: item
            types:
              item:
                -webide-representation: '{tag}'
                seq:
                  - id: tag
                    type: str
                    size: 4
            """;

        var only = Node(Parse(yaml, "fmt "u8.ToArray()), "only");

        Assert.Equal((null, "fmt", "fmt "), (only.Heading, only.Detail, only.Description));
    }

    [Fact]
    public void Heading_ShowsAFourCcEnumAsText()
    {
        const string yaml = """
            meta:
              id: t
              endian: be
            seq:
              - id: items
                type: item
                repeat: eos
            types:
              item:
                -webide-representation: '{code} [{n:dec}b]'
                seq:
                  - id: code
                    type: u4
                    enum: codes
                  - id: n
                    type: u1
            -zeroichi-fourcc-enums: [codes]
            enums:
              codes:
                0x76696473: video
            """;

        var item = Node(Parse(yaml, "vids\u0007"u8.ToArray()), "items/items[0]");

        Assert.Equal(("vids (video)", "[7b]"), (item.Heading, item.Detail));
    }

    [Fact]
    public void Heading_IsLimitedLikeOtherText()
    {
        const string yaml = """
            meta:
              id: t
              encoding: ASCII
            seq:
              - id: items
                type: item
                repeat: eos
            types:
              item:
                -webide-representation: '{tag}'
                seq:
                  - id: tag
                    type: str
                    size: 65
            """;

        var item = Node(Parse(yaml, Encoding.ASCII.GetBytes(new string('x', 65))), "items/items[0]");

        Assert.Equal(new string('x', 64) + " ...", item.Heading);
    }

    [Fact]
    public void Description_KeepsTheWholeSummary()
    {
        var item = Node(Parse(ItemsYaml("{tag} [{n:dec}b]"), "fmt \u0001\u0005"u8.ToArray()), "items/items[0]");

        Assert.Equal("fmt  [5b]", item.Description);
    }

    private const string Types = """
        types:
          named:
            -webide-representation: '{tag}'
            seq:
              - id: tag
                type: str
                size: 1
          color:
            -webide-representation: 'rgb({tag})'
            seq:
              - id: tag
                type: str
                size: 1
        """;

    private static string Marked(string members, byte[] data)
    {
        var root = Parse($"meta:\n  id: t\n  encoding: ASCII\n{members}\n{Types}", data);
        return string.Join(",", root.Children.Where(c => c.IsHeadingList).Select(c => c.Name));
    }

    [Fact]
    public void IsHeadingList_MarksTheOnlyListWithHeadings()
    {
        const string members = """
            seq:
              - id: numbers
                type: u1
                repeat: expr
                repeat-expr: 1
              - id: colors
                type: color
                repeat: expr
                repeat-expr: 1
              - id: items
                type: named
                repeat: eos
            """;

        Assert.Equal("items", Marked(members, "1ab"u8.ToArray()));
    }

    [Fact]
    public void IsHeadingList_IncludesInstances()
    {
        const string members = """
            instances:
              items:
                pos: 0
                type: named
                repeat: eos
            """;

        Assert.Equal("items", Marked(members, "ab"u8.ToArray()));
    }

    [Fact]
    public void IsHeadingList_LooksIntoSwitchedTypes()
    {
        const string members = """
            seq:
              - id: items
                type:
                  switch-on: _index
                  cases:
                    0: named
                    _: color
                repeat: eos
            """;

        Assert.Equal("items", Marked(members, "ab"u8.ToArray()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void IsHeadingList_MarksNothingWhenTheTypeHasTwo(int firstCount)
    {
        var members = $"""
            seq:
              - id: first
                type: named
                repeat: expr
                repeat-expr: {firstCount}
              - id: second
                type: named
                repeat: eos
            """;

        Assert.Equal("", Marked(members, "ab"u8.ToArray()));
    }
}
