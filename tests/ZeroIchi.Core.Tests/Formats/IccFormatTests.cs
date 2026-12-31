using ZeroIchi.Models.FileStructure;
using static ZeroIchi.Tests.Formats.BuiltinFormat;
using static ZeroIchi.Tests.Ksy.Runtime.KsyTestRunner;

namespace ZeroIchi.Tests.Formats;

public sealed class IccFormatTests
{
    private static readonly byte[] Header =
    [
        0, 0, 0, 176, .. "appl"u8, 4, 0, 0, 0, .. "scnr"u8, .. "RGB "u8, .. "XYZ "u8, .. new byte[12],
        .. "acsp"u8, .. "APPL"u8, .. new byte[4], .. "EPSO"u8, .. new byte[4], .. new byte[8], .. new byte[4],
        .. new byte[12], .. new byte[4], .. new byte[16], .. new byte[28],
    ];

    [Fact]
    public void Parse_ShowsTheIdentifiersAsText()
    {
        var root = Parse("image/icc_4",
        [
            .. Header, 0, 0, 0, 2,
            .. "cprt"u8, 0, 0, 0, 156, 0, 0, 0, 16,
            .. "zzzz"u8, 0, 0, 0, 172, 0, 0, 0, 4,
            .. "mluc"u8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 12,
            1, 2, 3, 4,
        ]);

        Assert.Equal("", Errors(root));
        AssertValues(root,
            ("header/preferred_cmm_type", "appl (apple_cmm)", ValueKind.Ascii),
            ("header/device_class", "scnr (input_device_profile)", ValueKind.Ascii),
            ("header/color_space", "RGB ", ValueKind.Ascii),
            ("header/primary_platform", "APPL (apple_computer_inc)", ValueKind.Ascii),
            ("header/device_manufacturer/device_manufacturer", "EPSO (epson)", ValueKind.Ascii),
            ("header/creator/device_manufacturer", "0", ValueKind.Numeric),
            ("tag_table/tags/tags[0]/tag_signature", "cprt (copyright)", ValueKind.Ascii),
            ("tag_table/tags/tags[0]/tag_data_element/tag_type", "mluc (multi_localized_unicode_type)", ValueKind.Ascii),
            ("tag_table/tags/tags[0]/tag_data_element/tag_data/number_of_records", "0", ValueKind.Numeric),
            ("tag_table/tags/tags[1]/tag_signature", "zzzz", ValueKind.Ascii),
            ("tag_table/tags/tags[1]/tag_data_element", "01 02 03 04", ValueKind.Bytes));
    }

    [Fact]
    public void Parse_NamesTheElements()
    {
        var root = Parse("image/icc_4",
            [.. Header, 0, 0, 0, 1, .. "rXYZ"u8, 0, 0, 0, 144, 0, 0, 0, 20, .. "XYZ "u8, .. new byte[16]]);

        Assert.Equal("", Errors(root));
        AssertHeadings(Node(root, "tag_table/tags"), ("rXYZ (red_matrix_column)", "[20b]"));
    }
}
