using System.Text;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.FileStructure;
using ZeroIchi.Models.FileStructure.Ksy.Model;
using ZeroIchi.Models.FileStructure.Ksy.Runtime;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Tests.ViewModels;

public sealed class StructureTreeRowsTests
{
    private static string ItemsYaml(string representation = "{tag}", string? repeatUntil = null) => $$"""
        meta:
          id: t
          encoding: ASCII
          endian: le
        seq:
          - id: magic
            type: u2
          - id: items
            type: item
            {{(repeatUntil is null ? "repeat: expr" : "repeat: until")}}
            {{(repeatUntil is null ? "repeat-expr: magic" : $"repeat-until: {repeatUntil}")}}
          - id: tail
            type: u1
        types:
          item:
            -webide-representation: '{{representation}}'
            seq:
              - id: tag
                type: str
                size: 4
              - id: n
                type: u1
        """;

    private static byte[] Items(int count, params string[] items) =>
        [(byte)count, (byte)(count >> 8), .. items.SelectMany(Encoding.ASCII.GetBytes)];

    private static FileStructureNode Parse(string yaml, byte[] data) =>
        KsyInterpreter.Parse(KsyModelBuilder.Parse(yaml).Format!, new ArrayByteBuffer(data));

    private static List<StructureTreeRow> Rows(string yaml, byte[] data) => StructureTreeRows.Children(Parse(yaml, data), "");

    private static string Names(IEnumerable<StructureTreeRow> rows) =>
        string.Join(",", rows.Select(r => r.Node.IsUnparsed ? "unparsed" : r.Node.Heading ?? r.Node.Name));

    [Fact]
    public void Children_ReplacesTheListWithItsElements()
    {
        var rows = Rows(ItemsYaml(), Items(2, "aaaa\u0001", "bbbb\u0002", "\u0003"));

        Assert.Equal("magic,aaaa,bbbb,tail", Names(rows));
        Assert.Equal([("/magic", null), ("/items/items[0]", "/items"), ("/items/items[1]", "/items"), ("/tail", null)],
            rows.Select(r => (r.Key, r.OmittedListKey)));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1000, true)]
    [InlineData(1001, false)]
    public void Children_ReplacesOnlyListsOfOneToOneThousandElements(int count, bool replaced)
    {
        var rows = Rows(ItemsYaml(), Items(count, [.. Enumerable.Repeat("aaaa\u0001", count), "\u0003"]));

        Assert.Equal(replaced ? count + 2 : 3, rows.Count);
        Assert.Equal(replaced, rows.All(r => r.Node.Name != "items"));
    }

    [Fact]
    public void Children_KeepsAListWithAnError()
    {
        var rows = Rows(ItemsYaml(repeatUntil: "1 / _.n == 0"), Items(0, "aaaa\u0001", "bbbb\u0000", "\u0003"));

        Assert.Equal("magic,items,unparsed", Names(rows));
        Assert.NotNull(rows[1].Node.Error);
        Assert.Equal("aaaa,bbbb", Names(StructureTreeRows.Children(rows[1].Node, rows[1].Key)));
    }

    [Fact]
    public void Children_KeepsAListWithoutHeadings()
    {
        var rows = Rows(ItemsYaml("{n:dec}"), Items(1, "aaaa\u0001", "\u0003"));

        Assert.Equal("magic,items,tail", Names(rows));
    }

    [Fact]
    public void Children_InlinesATruncatedList()
    {
        var rows = Rows(ItemsYaml(), Items(3, "aaaa\u0001", "bbbb"));

        Assert.Equal("magic,aaaa,items[1],unparsed", Names(rows));
        Assert.True(rows[2].Node.IsIncomplete);
    }

    [Fact]
    public void Children_KeepsTheOriginalNameOfABrokenElement()
    {
        var rows = Rows(ItemsYaml(), Items(3, "aaaa\u0001", "b\u0001bb\u0002", "cccc\u0003", "\u0004"));

        Assert.Equal("magic,aaaa,items[1],cccc,tail", Names(rows));
    }

    private const string BytesYaml = """
        meta:
          id: t
        seq:
          - id: a
            type: a
        types:
          a:
            seq:
              - id: bytes
                type: u1
                repeat: eos
        """;

    [Theory]
    [InlineData(48, "/a,/a/bytes")]
    [InlineData(49, "/a")]
    public void InitialExpansion_OpensWholeLevelsUpToFiftyRows(int count, string expected)
    {
        var expanded = StructureTreeRows.InitialExpansion(Parse(BytesYaml, new byte[count]));

        Assert.Equal(expected, string.Join(",", expanded.Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void InitialExpansion_IsEmptyWhenTheTopLevelIsAlreadyLong()
    {
        var root = Parse(ItemsYaml(), Items(60, [.. Enumerable.Repeat("aaaa\u0001", 60), "\u0003"]));

        Assert.Empty(StructureTreeRows.InitialExpansion(root));
    }
}
