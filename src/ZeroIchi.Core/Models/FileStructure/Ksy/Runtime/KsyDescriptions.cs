using System;
using System.Globalization;
using System.Text;
using ZeroIchi.Models.FileStructure.Ksy.Expressions;

namespace ZeroIchi.Models.FileStructure.Ksy.Runtime;

internal static class KsyDescriptions
{
    public const int StringLimit = 64;
    public const int BytesLimit = 16;

    public static (string Text, ValueKind Kind) Describe(KsValue value) => value.Kind switch
    {
        KsValueKind.Int => (NumberText.Integer(value.AsInt), ValueKind.Numeric),
        KsValueKind.Float => (NumberText.Float(value.AsFloat), ValueKind.Numeric),
        KsValueKind.Bool => (NumberText.Boolean(value.AsBool), ValueKind.Numeric),
        KsValueKind.Enum when value.EnumType.TryGetFourCc(value.EnumValue, out var code, out var name) =>
            (NumberText.FourCc(code, name), ValueKind.Ascii),
        KsValueKind.Enum => (NumberText.Enum(value.EnumValue, value.EnumType.GetName(value.EnumValue)), ValueKind.Numeric),
        KsValueKind.String => (Truncate(value.AsString), ValueKind.Ascii),
        KsValueKind.Bytes => (Bytes(value.AsBytes), ValueKind.Bytes),
        _ => ("", ValueKind.None),
    };

    public static string Truncate(string text)
    {
        var count = 0;
        var index = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (count == StringLimit) return $"{text[..index]} ...";
            index += rune.Utf16SequenceLength;
            count++;
        }
        return text;
    }

    public static string Bytes(IKsBytes bytes)
    {
        var prefix = bytes is KsStreamBytes stream
            ? stream.Prefix(BytesLimit)
            : bytes.ToArray()[..(int)Math.Min(BytesLimit, bytes.Length)];
        var text = Hex(prefix);
        return bytes.Length > BytesLimit ? $"{text} ..." : text;
    }

    public static bool IsPrintable(ReadOnlySpan<byte> bytes) => !bytes.ContainsAnyExceptInRange((byte)0x20, (byte)0x7E);

    public static string Text(IKsBytes bytes) => Truncate(Encoding.ASCII.GetString(bytes.ToArray()));

    public static string Hex(ReadOnlySpan<byte> bytes)
    {
        var sb = new StringBuilder(bytes.Length * 3);
        foreach (var b in bytes)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(b.ToString("X2", CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }
}
