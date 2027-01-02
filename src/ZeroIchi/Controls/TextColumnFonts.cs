using Avalonia.Media;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ZeroIchi.Controls;

// Set once by App at startup
internal static class TextColumnFonts
{
    public static IReadOnlyList<string> FallbackFamilyNames { get; set; } = [];

    public static CultureInfo FallbackCulture { get; set; } = CultureInfo.InvariantCulture;

    public static FontFamily Family => new(string.Join(", ", FallbackFamilyNames.Prepend(HexViewControl.MonoFontFamily)));
}
