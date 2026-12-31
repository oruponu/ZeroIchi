using System.Buffers.Binary;
using System.Text;
using ZeroIchi.Models.FileStructure;
using static ZeroIchi.Tests.Formats.BuiltinFormat;
using static ZeroIchi.Tests.Ksy.Runtime.KsyTestRunner;

namespace ZeroIchi.Tests.Formats;

public sealed class QuickTimeMovFormatTests
{
    private const ulong CreationTime = 0x1_0000_0002;
    private const ulong ModificationTime = 0x1_0000_0003;
    private const ulong LongDuration = 0x1_0000_0BB8;

    private static byte[] Atom(string type, byte[] body) => [.. U4((uint)(8 + body.Length)), .. Encoding.ASCII.GetBytes(type), .. body];

    private static byte[] U2(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] U4(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] U8(ulong value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Time(byte version, ulong value) => version == 1 ? U8(value) : U4((uint)value);

    private static byte[] Mvhd(byte version, ulong duration) =>
    [
        version, 0, 0, 0,
        .. Time(version, CreationTime), .. Time(version, ModificationTime),
        .. U4(1000), .. Time(version, duration),
        .. U4(0x0001_0000), .. U2(0x0100), .. new byte[10], .. new byte[36], .. new byte[24],
        .. U4(2),
    ];

    private static byte[] Tkhd(byte version, ulong duration) =>
    [
        version, 0, 0, 0,
        .. Time(version, CreationTime), .. Time(version, ModificationTime),
        .. U4(1), .. new byte[4], .. Time(version, duration),
        .. new byte[8], .. U2(0), .. U2(0), .. U2(0x0100), .. U2(0), .. new byte[36], .. U4(0), .. U4(0),
    ];

    private static byte[] Headers(byte version, ulong duration) =>
        [.. Atom("mvhd", Mvhd(version, duration)), .. Atom("tkhd", Tkhd(version, duration))];

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Parse_Version0Headers_ReadFourByteTimes(byte version)
    {
        var root = Parse("media/quicktime_mov", Headers(version, 3000));

        Assert.Equal("", Errors(root));
        var mvhd = Node(root, "atoms/items/items[0]/body");
        Assert.Equal("1000", Node(mvhd, "time_scale").Description);
        Assert.Equal(("3000", 4L), (Node(mvhd, "duration").Description, Node(mvhd, "duration").Length));
        Assert.Equal("2", Node(mvhd, "next_track_id").Description);
        var tkhd = Node(root, "atoms/items/items[1]/body");
        Assert.Equal("1", Node(tkhd, "track_id").Description);
        Assert.Equal(4L, Node(tkhd, "creation_time").Length);
        Assert.Equal(("3000", 4L), (Node(tkhd, "duration").Description, Node(tkhd, "duration").Length));
    }

    [Fact]
    public void Parse_Version1Headers_ReadEightByteTimes()
    {
        var root = Parse("media/quicktime_mov", Headers(1, LongDuration));

        Assert.Equal("", Errors(root));
        var mvhd = Node(root, "atoms/items/items[0]/body");
        Assert.Equal(("4294967298", 8L), (Node(mvhd, "creation_time").Description, Node(mvhd, "creation_time").Length));
        Assert.Equal(("4294967299", 8L), (Node(mvhd, "modification_time").Description, Node(mvhd, "modification_time").Length));
        Assert.Equal("1000", Node(mvhd, "time_scale").Description);
        Assert.Equal(("4294970296", 8L), (Node(mvhd, "duration").Description, Node(mvhd, "duration").Length));
        Assert.Equal("2", Node(mvhd, "next_track_id").Description);
        var tkhd = Node(root, "atoms/items/items[1]/body");
        Assert.Equal(("4294967298", 8L), (Node(tkhd, "creation_time").Description, Node(tkhd, "creation_time").Length));
        Assert.Equal(("4294967299", 8L), (Node(tkhd, "modification_time").Description, Node(tkhd, "modification_time").Length));
        Assert.Equal("1", Node(tkhd, "track_id").Description);
        Assert.Equal(("4294970296", 8L), (Node(tkhd, "duration").Description, Node(tkhd, "duration").Length));
    }

    [Fact]
    public void Parse_ShowsTheIdentifiersAsText()
    {
        var root = Parse("media/quicktime_mov",
        [
            .. Atom("ftyp", [.. "isom"u8, 0, 0, 2, 0, .. "3gp4"u8]),
            .. Atom("moov", Atom("free", [1])),
            .. Atom("uuid", [1, 2]),
        ]);

        Assert.Equal("", Errors(root));
        AssertValues(Node(root, "atoms/items"),
            ("items[0]/atom_type", "ftyp", ValueKind.Ascii),
            ("items[0]/body/major_brand", "isom", ValueKind.Ascii),
            ("items[0]/body/compatible_brands/compatible_brands[0]", "3gp4", ValueKind.Ascii),
            ("items[1]/body/items/items[0]/atom_type", "free", ValueKind.Ascii),
            ("items[2]/atom_type", "uuid", ValueKind.Ascii),
            ("items[2]/body", "01 02", ValueKind.Bytes));
    }

    [Fact]
    public void Parse_OpenEndedAtomAfterOtherAtoms_EndsAtTheFileEnd()
    {
        byte[] head = [.. Atom("ftyp", [.. "isom"u8, 0, 0, 2, 0, .. "isom"u8]), .. Atom("free", [1, 2, 3])];
        var root = Parse("media/quicktime_mov", [.. head, 0, 0, 0, 0, .. "mdat"u8, 9, 9, 9, 9, 9]);

        Assert.Equal("", Errors(root));
        var body = Node(root, "atoms/items/items[2]/body");
        Assert.Equal((head.Length + 8L, 5L), (body.Offset, body.Length));
    }

    [Fact]
    public void Parse_OpenEndedAtomInsideAContainer_EndsAtTheContainerEnd()
    {
        var root = Parse("media/quicktime_mov",
            [.. Atom("moov", [.. Atom("free", [1]), 0, 0, 0, 0, .. "free"u8, 7, 7, 7]), .. Atom("free", [5, 5])]);

        Assert.Equal("", Errors(root));
        Assert.Equal(3L, Node(root, "atoms/items/items[0]/body/items/items[1]/body").Length);
        Assert.Equal(2L, Node(root, "atoms/items/items[1]/body").Length);
    }

    [Fact]
    public void Parse_LargeSizeAtom_UsesTheSixtyFourBitLength()
    {
        var root = Parse("media/quicktime_mov",
            [0, 0, 0, 1, .. "mdat"u8, .. U8(19), 4, 4, 4, .. Atom("free", [6])]);

        Assert.Equal("", Errors(root));
        var body = Node(root, "atoms/items/items[0]/body");
        Assert.Equal((16L, 3L), (body.Offset, body.Length));
        Assert.Equal(1L, Node(root, "atoms/items/items[1]/body").Length);
    }

    [Fact]
    public void Parse_NamesTheElements()
    {
        var root = Parse("media/quicktime_mov", [.. Atom("ftyp", [.. "isom"u8, 0, 0, 2, 0]), .. Atom("free", [1])]);

        AssertHeadings(Node(root, "atoms/items"), ("ftyp", ""), ("free", ""));
    }
}
