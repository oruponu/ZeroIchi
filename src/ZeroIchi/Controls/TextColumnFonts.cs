using System.Collections.Generic;
using System.Globalization;

namespace ZeroIchi.Controls;

// Set once by App at startup
internal static class TextColumnFonts
{
    public static IReadOnlyList<string> FallbackFamilyNames { get; set; } = [];

    public static CultureInfo FallbackCulture { get; set; } = CultureInfo.InvariantCulture;
}
