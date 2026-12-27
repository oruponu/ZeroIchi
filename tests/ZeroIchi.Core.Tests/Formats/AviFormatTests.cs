using System.Text;
using ZeroIchi.Models.FileStructure;
using static ZeroIchi.Tests.Formats.BuiltinFormat;
using static ZeroIchi.Tests.Ksy.Runtime.KsyTestRunner;

namespace ZeroIchi.Tests.Formats;

public sealed class AviFormatTests
{
    private static byte[] Block(string fourCc, byte[] data) =>
        [.. Encoding.ASCII.GetBytes(fourCc), (byte)data.Length, (byte)(data.Length >> 8), 0, 0, .. data];

    private static byte[] List(string type, params byte[][] blocks) =>
        Block("LIST", [.. Encoding.ASCII.GetBytes(type), .. blocks.SelectMany(b => b)]);

    private static byte[] StreamHeader(string type, byte[] handler) =>
        Block("strh", [.. Encoding.ASCII.GetBytes(type), .. handler, .. new byte[48]]);

    private static byte[] Avi(params byte[][] blocks) => Block("RIFF", [.. "AVI "u8, .. blocks.SelectMany(b => b)]);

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
}
