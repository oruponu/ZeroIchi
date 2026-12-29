using System;
using System.Linq;
using System.Text;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Models.Search;

public static class SearchTextConverter
{
    public static string ToHex(string text) => HexText.Format(Encoding.UTF8.GetBytes(text));

    // Returns the input unchanged unless it is hex pairs separated by spaces that decode to visible text
    public static string ToUtf8(string hexText)
    {
        var pairs = hexText.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (pairs.Length < 2 || !pairs.All(pair => pair.Length == 2 && pair.All(char.IsAsciiHexDigit)))
            return hexText;

        var bytes = Convert.FromHexString(string.Concat(pairs));
        var cells = new TextCell[bytes.Length];
        Utf8TextDecoder.Decode(bytes, 0, cells);
        if (cells.Any(cell => cell.Kind == TextCellKind.Dot)) return hexText;

        var text = Encoding.UTF8.GetString(bytes);
        return string.IsNullOrWhiteSpace(text) ? hexText : text;
    }
}
