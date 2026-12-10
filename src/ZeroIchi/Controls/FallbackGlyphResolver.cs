using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace ZeroIchi.Controls;

internal sealed class FallbackGlyphResolver<TFont> where TFont : class
{
    public const int MaxCacheEntries = 65_536;

    private readonly IReadOnlyList<TFont> _fonts;
    private readonly Func<TFont, int, ushort> _getGlyph;
    private readonly Func<TFont, ushort, double> _getAdvance;
    private readonly Func<int, TFont?> _queryOs;
    private readonly Dictionary<int, (TFont? Font, ushort Glyph, double Advance)> _cache = [];

    // getGlyph returns 0 when the font has no glyph for the code point
    public FallbackGlyphResolver(IReadOnlyList<TFont> fonts, Func<TFont, int, ushort> getGlyph,
        Func<TFont, ushort, double> getAdvance, Func<int, TFont?> queryOs)
    {
        _fonts = fonts;
        _getGlyph = getGlyph;
        _getAdvance = getAdvance;
        _queryOs = queryOs;
    }

    public bool TryResolve(int codePoint, [NotNullWhen(true)] out TFont? font, out ushort glyph, out double advance)
    {
        if (!_cache.TryGetValue(codePoint, out var entry))
        {
            entry = Find(codePoint);
            if (_cache.Count >= MaxCacheEntries)
                _cache.Clear();
            _cache[codePoint] = entry;
        }

        (font, glyph, advance) = entry;
        return font is not null;
    }

    private (TFont?, ushort, double) Find(int codePoint)
    {
        foreach (var candidate in _fonts)
        {
            if (_getGlyph(candidate, codePoint) is var glyph and not 0)
                return (candidate, glyph, _getAdvance(candidate, glyph));
        }

        if (_queryOs(codePoint) is { } os && _getGlyph(os, codePoint) is var osGlyph and not 0)
            return (os, osGlyph, _getAdvance(os, osGlyph));

        return (null, 0, 0);
    }
}
