using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;

namespace ZeroIchi.Models.FileStructure;

internal static class FourCc
{
    private const uint Blank = 0x20202020;

    public static bool TryRead(Int128 value, bool littleEndian, out uint code)
    {
        code = 0;
        if (value < 0 || value > uint.MaxValue) return false;

        code = littleEndian ? BinaryPrimitives.ReverseEndianness((uint)value) : (uint)value;
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, code);
        return code != Blank && !bytes.ContainsAnyExceptInRange((byte)0x20, (byte)0x7E);
    }

    public static string Text(uint code)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, code);
        return Encoding.ASCII.GetString(bytes);
    }

    public static bool Matches(uint code, string name)
    {
        var bare = name.StartsWith("x_", StringComparison.Ordinal) ? name[2..] : name;
        return LettersAndDigits(Text(code)).Equals(LettersAndDigits(bare), StringComparison.OrdinalIgnoreCase);
    }

    private static string LettersAndDigits(string text) => string.Concat(text.Where(char.IsAsciiLetterOrDigit));
}
