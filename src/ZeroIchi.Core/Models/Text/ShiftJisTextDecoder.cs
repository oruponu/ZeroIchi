using System;
using System.Buffers;
using System.Linq;

namespace ZeroIchi.Models.Text;

public static class ShiftJisTextDecoder
{
    private const int FirstPair = 0x8140;
    private const int LastPair = 0xFCFC;
    private const int MiddleDotPair = 0x8145;

    private static readonly SearchValues<byte> LeadBytes = SearchValues.Create(
        [.. Enumerable.Range(0, 256).Select(b => (byte)b).Where(IsLead)]);

    private static readonly char[] PairCharacters = BuildPairCharacters();

    // Decodes data from data[0], which must start a character, and writes the cells for data[start .. start + cells.Length]
    public static void Decode(ReadOnlySpan<byte> data, int start, Span<TextCell> cells)
    {
        var end = start + cells.Length;
        var i = 0;
        while (i < end)
        {
            var b = data[i];
            if (IsLead(b) && i + 1 < data.Length && IsTrail(data[i + 1]))
            {
                var character = PairCharacters[(b << 8 | data[i + 1]) - FirstPair];
                if (character != 0)
                {
                    TextCellWriter.WriteCharacter(cells, i - start, character, 2);
                    i += 2;
                    continue;
                }

                // The ASCII trail byte of an unassigned pair is read again on its own
                var length = data[i + 1] < 0x80 ? 1 : 2;
                TextCellWriter.WriteDots(cells, i - start, length);
                i += length;
                continue;
            }

            if (b is >= 0x20 and <= 0x7E)
                TextCellWriter.WriteSingle(cells, i - start, b);
            else if (b is >= 0xA1 and <= 0xDF)
                TextCellWriter.WriteSingle(cells, i - start, 0xFF61 + b - 0xA1);
            else
                TextCellWriter.WriteDots(cells, i - start, 1);
            i++;
        }
    }

    // A byte that cannot be a lead byte always ends a character, and the lead bytes after it pair up from there
    public static int CountTrailingLeadBytes(ReadOnlySpan<byte> data) =>
        data.Length - 1 - data.LastIndexOfAnyExcept(LeadBytes);

    private static bool IsLead(byte b) => b is >= 0x81 and <= 0x9F or >= 0xE0 and <= 0xFC;

    private static bool IsTrail(byte b) => b is >= 0x40 and <= 0xFC and not 0x7F;

    private static char[] BuildPairCharacters()
    {
        var characters = new char[LastPair - FirstPair + 1];
        Span<char> decoded = stackalloc char[2];
        for (var pair = FirstPair; pair <= LastPair; pair++)
        {
            var (lead, trail) = ((byte)(pair >> 8), (byte)pair);
            if (!IsLead(lead) || !IsTrail(trail)) continue;

            // Unassigned pairs decode to a middle dot
            ShiftJisEncoding.Instance.GetChars([lead, trail], decoded);
            if (decoded[0] != '\u30FB' || pair == MiddleDotPair)
                characters[pair - FirstPair] = decoded[0];
        }
        return characters;
    }
}
