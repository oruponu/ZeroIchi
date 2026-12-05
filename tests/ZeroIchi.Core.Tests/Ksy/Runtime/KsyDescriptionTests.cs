using System.Buffers.Binary;
using System.Globalization;
using static ZeroIchi.Tests.Ksy.Runtime.KsyTestRunner;

namespace ZeroIchi.Tests.Ksy.Runtime;

public sealed class KsyDescriptionTests
{
    [Theory]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    [InlineData("ja-JP")]
    public void Description_OfNumbersIsTheSameUnderAnyCulture(string culture)
    {
        var data = new List<byte> { 0xFB };
        data.AddRange(Enumerable.Repeat((byte)0xFF, 8));
        foreach (var value in new[] { double.NaN, -0.0, 1e300 })
        {
            var bytes = new byte[8];
            BinaryPrimitives.WriteDoubleBigEndian(bytes, value);
            data.AddRange(bytes);
        }
        data.AddRange([7, 1, 0x80]);
        var original = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var root = Parse("""
                meta:
                  id: x
                  endian: be
                seq:
                  - id: small
                    type: s1
                  - id: big
                    type: u8
                  - id: nan
                    type: f8
                  - id: negative_zero
                    type: f8
                  - id: huge
                    type: f8
                  - id: unnamed
                    type: u1
                    enum: e
                  - id: named
                    type: u1
                    enum: e
                  - id: flag
                    type: b1
                instances:
                  bigger:
                    value: big * 16
                enums:
                  e:
                    1: one
                """, [.. data]);
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

            var names = new[] { "small", "big", "bigger", "nan", "negative_zero", "huge", "flag", "unnamed", "named" };
            Assert.Equal(
                ["-5", "18446744073709551615", "295147905179352825840", "NaN", "-0", "1E+300", "true", "7", "1 (one)"],
                names.Select(name => Node(root, name).Description));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
