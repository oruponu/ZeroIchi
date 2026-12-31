using System.Text;
using ZeroIchi.Models.FileStructure;
using static ZeroIchi.Tests.Formats.BuiltinFormat;
using static ZeroIchi.Tests.Ksy.Runtime.KsyTestRunner;

namespace ZeroIchi.Tests.Formats;

public sealed class AviFormatTests
{
    private static byte[] Block(string fourCc, byte[] data, bool pad = true) =>
    [
        .. Encoding.ASCII.GetBytes(fourCc), (byte)data.Length, (byte)(data.Length >> 8), 0, 0, .. data,
        .. pad && data.Length % 2 != 0 ? [(byte)0] : Array.Empty<byte>(),
    ];

    private static byte[] List(string type, params byte[][] blocks) =>
        Block("LIST", [.. Encoding.ASCII.GetBytes(type), .. blocks.SelectMany(b => b)]);

    private static byte[] StreamHeader(string type, byte[] handler) =>
        Block("strh", [.. Encoding.ASCII.GetBytes(type), .. handler, .. new byte[48]]);

    private static byte[] Avi(params byte[][] blocks) => Block("RIFF", [.. "AVI "u8, .. blocks.SelectMany(b => b)], pad: false);

    [Fact]
    public void Parse_ShowsTheIdentifiersAsText()
    {
        var root = Parse("media/avi", Avi(
            List("hdrl", StreamHeader("vids", "H264"u8.ToArray()), StreamHeader("auds", [0x55, 0, 0, 0])),
            List("movi", Block("00dc", [1, 2, 3, 4]))));

        Assert.Equal("", Errors(root));
        AssertValues(Node(root, "data/entries"),
            ("entries[0]/four_cc", "LIST", ValueKind.Ascii),
            ("entries[0]/data/list_type", "hdrl", ValueKind.Ascii),
            ("entries[0]/data/data/entries/entries[0]/four_cc", "strh", ValueKind.Ascii),
            ("entries[0]/data/data/entries/entries[0]/data/fcc_type", "vids", ValueKind.Ascii),
            ("entries[0]/data/data/entries/entries[0]/data/fcc_handler", "H264", ValueKind.Ascii),
            ("entries[0]/data/data/entries/entries[1]/data/fcc_handler", "85 (mp3)", ValueKind.Numeric),
            ("entries[1]/data/data/entries/entries[0]/four_cc", "00dc", ValueKind.Ascii),
            ("entries[1]/data/data/entries/entries[0]/data", "01 02 03 04", ValueKind.Bytes));
    }

    [Fact]
    public void Parse_SkipsThePaddingAfterAnOddSizedBlock()
    {
        var root = Parse("media/avi", Avi(List("movi", Block("01wb", [1, 2, 3]), Block("00dc", [4, 5]))));

        Assert.Equal("", Errors(root));
        var entries = Node(root, "data/entries/entries[0]/data/data/entries");
        Assert.Equal("entries[0],entries[1]", Names(entries));
        Assert.Equal((35L, 1L), (Node(entries, "entries[0]/padding").Offset, Node(entries, "entries[0]/padding").Length));
        var next = Node(entries, "entries[1]");
        Assert.Equal((36L, 10L, "00dc"), (next.Offset, next.Length, Node(next, "four_cc").Description));
    }

    [Fact]
    public void Parse_LastOddSizedBlockMayEndWithoutPadding()
    {
        var root = Parse("media/avi", Avi(Block("JUNK", [1, 2, 3], pad: false)));

        Assert.Equal("", Errors(root));
        Assert.Equal("four_cc,block_size,data", Names(Node(root, "data/entries/entries[0]")));
    }

    [Fact]
    public void Parse_NamesTheElements()
    {
        var root = Parse("media/avi", Avi(List("movi", Block("00dc", [1, 2]))));

        AssertHeadings(Node(root, "data/entries"), ("LIST", ""));
        AssertHeadings(Node(root, "data/entries/entries[0]/data/data/entries"), ("00dc", ""));
    }
}
