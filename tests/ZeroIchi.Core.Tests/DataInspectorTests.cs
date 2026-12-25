using System.Globalization;
using System.Text;
using ZeroIchi.Models;
using ZeroIchi.Models.Buffers;

namespace ZeroIchi.Tests;

public sealed class DataInspectorTests
{
    static DataInspectorTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private const long HugeLength = 3L * 1024 * 1024 * 1024;

    [Fact]
    public void Inspect_AtStartOfBufferLargerThanIntRange_ReturnsEntries()
    {
        var buffer = new SparseByteBuffer(HugeLength, (0, [1, 2, 3, 4, 5, 6, 7, 8]));

        var entries = DataInspector.Inspect(buffer, 0, bigEndian: false);

        Assert.Equal("1", entries.Single(e => e.Label == "UInt8").Value);
        Assert.Equal("513", entries.Single(e => e.Label == "UInt16").Value);
    }

    [Fact]
    public void Inspect_AtOffsetBeyondIntRange_ReadsPlantedBytes()
    {
        const long offset = 0x8000_0000L;
        var buffer = new SparseByteBuffer(HugeLength, (offset, [0x2A, 0, 0, 0, 0, 0, 0, 0]));

        var entries = DataInspector.Inspect(buffer, offset, bigEndian: false);

        Assert.Equal("42", entries.Single(e => e.Label == "UInt8").Value);
    }

    private static string? InspectUnder(string culture, byte[] bytes, string label)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            return DataInspector.Inspect(new ArrayByteBuffer(bytes), 0, bigEndian: false).Single(e => e.Label == label).Value;
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("Float", new byte[] { 0x00, 0x00, 0xC0, 0x3F, 0, 0, 0, 0 })]
    [InlineData("Double", new byte[] { 0, 0, 0, 0, 0, 0, 0xF8, 0x3F })]
    public void Inspect_FloatingPointUnderACommaDecimalCulture_UsesAPeriod(string label, byte[] bytes)
    {
        Assert.Equal("1.5", InspectUnder("de-DE", bytes, label));
    }

    [Theory]
    [InlineData("Int8")]
    [InlineData("Int16")]
    [InlineData("Int32")]
    [InlineData("Int64")]
    public void Inspect_NegativeIntegerUnderACultureWithAnotherMinusSign_UsesAHyphenMinus(string label)
    {
        Assert.Equal("-1", InspectUnder("sv-SE", [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF], label));
    }

    [Fact]
    public void Inspect_InfinityUnderJapaneseCulture_IsSpelledOut()
    {
        Assert.Equal("Infinity", InspectUnder("ja-JP", [0x00, 0x00, 0x80, 0x7F, 0, 0, 0, 0], "Float"));
    }

    [Fact]
    public void Inspect_NearEndOfBuffer_OmitsEntriesWiderThanRemainingBytes()
    {
        var buffer = new SparseByteBuffer(HugeLength, (HugeLength - 2, [0xAA, 0xBB]));

        var entries = DataInspector.Inspect(buffer, HugeLength - 2, bigEndian: false);

        Assert.Contains(entries, e => e.Label == "UInt16");
        Assert.DoesNotContain(entries, e => e.Label == "UInt32");
    }

    private static string? InspectCharacter(string label, byte[] bytes) =>
        DataInspector.Inspect(new ArrayByteBuffer(bytes), 0, bigEndian: false).Single(e => e.Label == label).Value;

    [Theory]
    [InlineData("ASCII", new byte[] { 0x00 })]
    [InlineData("UTF-8", new byte[] { 0x00 })]
    [InlineData("UTF-8", new byte[] { 0xFF })]
    [InlineData("UTF-8", new byte[] { 0xE2, 0x80 })]
    [InlineData("UTF-16", new byte[] { 0x00, 0xDC })]
    [InlineData("Shift-JIS", new byte[] { 0xFF })]
    public void Inspect_UnreadableCharacter_HasNoValue(string label, byte[] bytes)
    {
        Assert.Null(InspectCharacter(label, bytes));
    }

    [Theory]
    [InlineData("UTF-8", new byte[] { 0xE2, 0x80, 0x94 })]
    [InlineData("UTF-16", new byte[] { 0x14, 0x20 })]
    public void Inspect_EmDash_IsAValue(string label, byte[] bytes)
    {
        Assert.Equal("—", InspectCharacter(label, bytes));
    }
}
