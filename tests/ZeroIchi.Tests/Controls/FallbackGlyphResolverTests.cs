using ZeroIchi.Controls;

namespace ZeroIchi.Tests.Controls;

public sealed class FallbackGlyphResolverTests
{
    private const int Kanji = '漢';
    private const int Emoji = 0x1F600;

    private readonly Dictionary<string, HashSet<int>> _glyphs = new()
    {
        ["mono"] = ['A'],
        ["cjk"] = ['A', Kanji],
        ["emoji"] = [Emoji],
        ["other"] = [],
    };

    private int _glyphLookups;
    private int _advanceLookups;
    private int _osQueries;

    private ushort GetGlyph(string font, int codePoint)
    {
        _glyphLookups++;
        return _glyphs[font].Contains(codePoint) ? (ushort)(codePoint % 1000 + 1) : (ushort)0;
    }

    private double GetAdvance(string font, ushort glyph)
    {
        _advanceLookups++;
        return glyph * 0.5;
    }

    private FallbackGlyphResolver<string> Create(string[] fonts, string? osFont) =>
        new(fonts, GetGlyph, GetAdvance, _ =>
        {
            _osQueries++;
            return osFont;
        });

    [Fact]
    public void TryResolve_InTheList_UsesTheFirstFontThatHasIt()
    {
        var resolver = Create(["mono", "cjk"], null);

        Assert.True(resolver.TryResolve('A', out var latin, out _, out _));
        Assert.True(resolver.TryResolve(Kanji, out var kanji, out var glyph, out _));

        Assert.Equal("mono", latin);
        Assert.Equal("cjk", kanji);
        Assert.NotEqual(0, glyph);
        Assert.Equal(0, _osQueries);
    }

    [Fact]
    public void TryResolve_Found_ReturnsTheAdvanceOfTheGlyph()
    {
        var resolver = Create(["mono", "cjk"], null);

        Assert.True(resolver.TryResolve(Kanji, out _, out var glyph, out var advance));

        Assert.Equal(glyph * 0.5, advance);
    }

    [Fact]
    public void TryResolve_NotInTheList_UsesTheOsFont()
    {
        var resolver = Create(["mono"], "emoji");

        Assert.True(resolver.TryResolve(Emoji, out var font, out _, out _));

        Assert.Equal("emoji", font);
        Assert.Equal(1, _osQueries);
    }

    [Fact]
    public void TryResolve_EmptyList_UsesTheOsFont()
    {
        var resolver = Create([], "cjk");

        Assert.True(resolver.TryResolve(Kanji, out var font, out _, out _));

        Assert.Equal("cjk", font);
    }

    [Fact]
    public void TryResolve_NotFoundAnywhere_ReturnsFalseAndQueriesOnce()
    {
        var resolver = Create(["mono"], null);

        Assert.False(resolver.TryResolve(Kanji, out _, out _, out _));
        Assert.False(resolver.TryResolve(Kanji, out _, out _, out _));

        Assert.Equal(1, _osQueries);
        Assert.Equal(0, _advanceLookups);
    }

    [Fact]
    public void TryResolve_OsFontWithoutTheGlyph_ReturnsFalse()
    {
        var resolver = Create(["mono"], "other");

        Assert.False(resolver.TryResolve(Kanji, out _, out _, out _));
    }

    [Fact]
    public void TryResolve_SameCodePoint_IsCached()
    {
        var resolver = Create(["mono", "cjk"], null);
        resolver.TryResolve(Kanji, out _, out _, out _);
        var lookups = _glyphLookups;
        var advanceLookups = _advanceLookups;

        resolver.TryResolve(Kanji, out _, out _, out _);

        Assert.Equal(lookups, _glyphLookups);
        Assert.Equal(advanceLookups, _advanceLookups);
    }

    [Fact]
    public void TryResolve_CacheFull_StartsOverOnTheNextNewEntry()
    {
        var resolver = Create(["mono"], null);
        for (var cp = 0x4E00; cp < 0x4E00 + FallbackGlyphResolver<string>.MaxCacheEntries; cp++)
            resolver.TryResolve(cp, out _, out _, out _);
        var queries = _osQueries;

        resolver.TryResolve(0x4E00, out _, out _, out _);
        Assert.Equal(queries, _osQueries);

        resolver.TryResolve(0x30000, out _, out _, out _);
        resolver.TryResolve(0x4E00, out _, out _, out _);
        Assert.Equal(queries + 2, _osQueries);
    }
}
