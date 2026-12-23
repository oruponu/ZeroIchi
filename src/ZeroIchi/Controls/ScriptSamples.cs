using Avalonia.Media.TextFormatting.Unicode;
using System;
using System.Linq;

namespace ZeroIchi.Controls;

// Avalonia stops asking the OS about a whole script when the first character it looks up in it has no font,
// so a character that fonts of the script always have goes first. App looks up the CJK scripts at startup.
internal static class ScriptSamples
{
    private static readonly int[] CodePoints =
    [
        // Common, Inherited, Latin, Greek, Cyrillic, Armenian, Hebrew, Arabic, Syriac, Thaana
        '!', 0x0301, 'A', 0x0391, 0x0410, 0x0531, 0x05D0, 0x0627, 0x0710, 0x0780,
        // Devanagari, Bengali, Gurmukhi, Gujarati, Oriya, Tamil, Telugu, Kannada, Malayalam, Sinhala
        0x0905, 0x0985, 0x0A05, 0x0A85, 0x0B05, 0x0B85, 0x0C05, 0x0C85, 0x0D05, 0x0D85,
        // Thai, Lao, Tibetan, Myanmar, Georgian, Ethiopic, Cherokee, Canadian Aboriginal, Khmer, Mongolian
        0x0E01, 0x0E81, 0x0F40, 0x1000, 0x10D0, 0x1200, 0x13A0, 0x1401, 0x1780, 0x1820,
        // Tagalog, Balinese, Glagolitic, Lisu, Brahmi, Kaithi, Khojki, Takri, Ahom, Kawi
        0x1703, 0x1B05, 0x2C00, 0xA4D0, 0x11005, 0x11083, 0x11200, 0x11680, 0x11700, 0x11F04,
        // Cuneiform, Egyptian hieroglyphs, Tangut
        0x12000, 0x13000, 0x17000,
    ];

    public static Func<int, TFont?> AskFirst<TFont>(Func<int, TFont?> queryOs) where TFont : class
    {
        var samples = CodePoints.ToDictionary(ScriptOf);
        return codePoint =>
        {
            if (samples.Remove(ScriptOf(codePoint), out var sample) && sample != codePoint)
                queryOs(sample);
            return queryOs(codePoint);
        };
    }

    private static Script ScriptOf(int codePoint) => new Codepoint((uint)codePoint).Script;
}
