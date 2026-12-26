using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ZeroIchi.Models.FileStructure;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Controls;

public partial class HexViewControl
{
    private static readonly IBrush UnderlineBrush = new SolidColorBrush(Color.FromArgb(0x59, 0xD4, 0xD4, 0xD4)).ToImmutable();
    private static readonly Lazy<FallbackGlyphResolver<GlyphTypeface>> TextColumnGlyphs = new(CreateTextColumnGlyphs);
    private static readonly Func<int, bool> CanDrawTextColumnCodePoint =
        codePoint => TextColumnGlyphs.Value.TryResolve(codePoint, out _, out _, out _);

    private void DrawHeader(DrawingContext context)
    {
        if (Buffer is not null)
        {
            var cursorCol = (int)(CursorPosition % BytesPerLine);
            var hasSelection = SelectionLength > 0;
            var selFirstCol = 0;
            var selLastCol = 0;
            long selLineSpan = 0;

            if (hasSelection)
            {
                var selEnd = SelectionStart + SelectionLength - 1;
                selFirstCol = (int)(SelectionStart % BytesPerLine);
                selLastCol = (int)(selEnd % BytesPerLine);
                selLineSpan = selEnd / BytesPerLine - SelectionStart / BytesPerLine;
            }

            bool IsHeaderHighlighted(int col) =>
                col == cursorCol || (hasSelection && (selLineSpan >= 2
                    || (selLineSpan == 0 ? col >= selFirstCol && col <= selLastCol
                                         : col >= selFirstCol || col <= selLastCol)));

            for (var i = 0; i < BytesPerLine; i++)
            {
                if (!IsHeaderHighlighted(i)) continue;

                var hasLeft = i > 0 && i != 8 && IsHeaderHighlighted(i - 1);
                var hasRight = i < BytesPerLine - 1 && i != 7 && IsHeaderHighlighted(i + 1);
                var r = HighlightCornerRadius;

                FillRoundedRect(context, i == cursorCol ? CursorBgBrush : SelectionBgBrush, HexCellRect(i, 0),
                    hasLeft ? 0 : r, hasRight ? 0 : r, hasRight ? 0 : r, hasLeft ? 0 : r);
            }
        }

        Span<char> chars = stackalloc char[BytesPerLine * 2];
        Span<double> xs = stackalloc double[BytesPerLine * 2];
        for (var i = 0; i < BytesPerLine; i++)
        {
            var x = _hexStartX + HexCharIndex(i) * _charWidth;
            chars[2 * i] = ToHexChar(i >> 4);
            xs[2 * i] = x;
            chars[2 * i + 1] = ToHexChar(i & 0xF);
            xs[2 * i + 1] = x + _charWidth;
        }
        DrawGlyphs(context, OffsetBrush, chars, xs, CellPaddingY);
    }

    private void DrawAddressHighlight(DrawingContext context, long byteOffset,
        double y, long selStart, long selEnd, long dataLength)
    {
        var cursor = CursorPosition;
        var hasSelection = SelectionLength > 0;
        var bytesInLine = Math.Max(0, Math.Min(BytesPerLine, dataLength - byteOffset));
        var cursorOnLine = cursor / BytesPerLine == byteOffset / BytesPerLine;
        var selectionOnLine = hasSelection && selStart < byteOffset + bytesInLine && selEnd > byteOffset;

        if (!cursorOnLine && !selectionOnLine) return;

        var addrAbove = IsAddrRowHighlighted(byteOffset - BytesPerLine);
        var addrBelow = IsAddrRowHighlighted(byteOffset + BytesPerLine);
        var r = HighlightCornerRadius;

        var offsetRect = new Rect(0, y, _offsetChars * _charWidth + 2 * CellPaddingX, _rowHeight);
        FillRoundedRect(context, cursorOnLine ? CursorBgBrush : SelectionBgBrush, offsetRect,
            addrAbove ? 0 : r, addrAbove ? 0 : r, addrBelow ? 0 : r, addrBelow ? 0 : r);
        return;

        bool IsAddrRowHighlighted(long rowOffset)
        {
            if (rowOffset < 0 || rowOffset > dataLength) return false;
            if (cursor / BytesPerLine == rowOffset / BytesPerLine) return true;
            var rowEnd = Math.Min(rowOffset + BytesPerLine, dataLength);
            return hasSelection && selStart < rowEnd && selEnd > rowOffset;
        }
    }

    private void DrawContentHighlights(DrawingContext context, long byteOffset, int bytesInLine,
        double y, long selStart, long selEnd)
    {
        var cursor = CursorPosition;
        var dataLength = Buffer?.Length ?? 0;

        var matchOffsets = SearchMatchOffsets;
        var matchLength = SearchMatchLength;
        var currentMatchOffset = CurrentSearchMatchOffset;
        if (matchOffsets.Length > 0 && matchLength > 0)
        {
            var lineEnd = byteOffset + bytesInLine;
            var firstMatch = FindFirstMatchInRange(matchOffsets, byteOffset - matchLength + 1);
            for (var m = firstMatch; m < matchOffsets.Length; m++)
            {
                var matchStart = matchOffsets[m];
                if (matchStart >= lineEnd) break;
                var matchEnd = matchStart + matchLength;
                var drawStart = Math.Max(matchStart, byteOffset);
                var drawEnd = Math.Min(matchEnd, lineEnd);
                var brush = matchStart == currentMatchOffset ? CurrentSearchMatchBrush : SearchMatchBrush;

                for (var byteIdx = drawStart; byteIdx < drawEnd; byteIdx++)
                {
                    var i = (int)(byteIdx - byteOffset);
                    var hexRect = HexCellRect(i, y);
                    var asciiRect = new Rect(AsciiCellX(i), y, _asciiCellWidth, _rowHeight);
                    context.DrawRectangle(brush, null, new RoundedRect(hexRect, HighlightCornerRadius));
                    context.DrawRectangle(brush, null, new RoundedRect(asciiRect, HighlightCornerRadius));
                }
            }
        }

        var matched = SearchMatchMask(byteOffset, dataLength);
        var highlighted = HighlightMask(byteOffset, cursor, selStart, selEnd, dataLength);

        var hovered = HoveredByteIndex - byteOffset;
        if (hovered >= 0 && hovered < bytesInLine && !IsSet(highlighted, (int)hovered))
        {
            var hexRect = HexCellRect((int)hovered, y);
            var asciiRect = new Rect(AsciiCellX((int)hovered), y, _asciiCellWidth, _rowHeight);
            context.DrawRectangle(HoverBgBrush, null, new RoundedRect(hexRect, HighlightCornerRadius));
            context.DrawRectangle(HoverBgBrush, null, new RoundedRect(asciiRect, HighlightCornerRadius));
        }

        if (highlighted != 0)
        {
            var above = HighlightMask(byteOffset - BytesPerLine, cursor, selStart, selEnd, dataLength);
            var below = HighlightMask(byteOffset + BytesPerLine, cursor, selStart, selEnd, dataLength);
            var cursorMask = cursor - byteOffset is >= 0 and < BytesPerLine ? 1 << (int)(cursor - byteOffset) : 0;
            FillCellRuns(context, SelectionBgBrush, SelectionBgBrush, y, highlighted & ~cursorMask, highlighted, above, below);
            var asciiActive = _activePane == HexViewPane.Ascii;
            FillCellRuns(context, asciiActive ? SelectionBgBrush : CursorBgBrush, asciiActive ? CursorBgBrush : SelectionBgBrush,
                y, highlighted & cursorMask, highlighted, above, below);
        }

        if (matched == 0) return;

        var current = currentMatchOffset >= 0
            ? RangeMask(byteOffset, currentMatchOffset, currentMatchOffset + matchLength)
            : 0;
        DrawCellLines(context, SearchMatchLineBrush, matched & (highlighted | current), y + 1);
    }

    private int SearchMatchMask(long rowOffset, long dataLength)
    {
        var offsets = SearchMatchOffsets;
        var length = SearchMatchLength;
        if (rowOffset < 0 || offsets.Length == 0 || length <= 0) return 0;

        var next = FindFirstMatchInRange(offsets, rowOffset);
        var coveredTo = next > 0 ? offsets[next - 1] + length : 0;
        var mask = 0;
        for (var i = 0; i < BytesPerLine && rowOffset + i < dataLength; i++)
        {
            if (next < offsets.Length && offsets[next] == rowOffset + i)
                coveredTo = offsets[next++] + length;
            if (rowOffset + i < coveredTo) mask |= 1 << i;
        }
        return mask;
    }

    private static int RangeMask(long rowOffset, long start, long end)
    {
        var from = Math.Max(start, rowOffset);
        var to = Math.Min(end, rowOffset + BytesPerLine);
        return from < to ? ((1 << (int)(to - from)) - 1) << (int)(from - rowOffset) : 0;
    }

    // Bit i is set when byte i of the row is the cursor (including the cell past the end) or selected
    private static int HighlightMask(long rowOffset, long cursor, long selStart, long selEnd, long dataLength)
    {
        if (rowOffset < 0 || rowOffset > dataLength) return 0;

        var mask = RangeMask(rowOffset, selStart, Math.Min(selEnd, dataLength));
        if (cursor <= dataLength && cursor - rowOffset is >= 0 and < BytesPerLine)
            mask |= 1 << (int)(cursor - rowOffset);
        return mask;
    }

    private static bool IsSet(int mask, int column) => (mask & (1 << column)) != 0;

    // Hex cells are not joined across the boundary between bytes 7 and 8
    private void FillCellRuns(DrawingContext context, IBrush hexBrush, IBrush asciiBrush, double y,
        int cells, int joined, int above, int below)
    {
        for (var first = 0; first < BytesPerLine; first++)
        {
            if (!IsSet(cells, first)) continue;

            var last = first;
            while (last < BytesPerLine - 1 && IsSet(cells, last + 1)) last++;

            var left = first > 0 && IsSet(joined, first - 1);
            var right = last < BytesPerLine - 1 && IsSet(joined, last + 1);

            if (first < 8 && last >= 8)
            {
                FillHexRun(first, 7, left, false);
                FillHexRun(8, last, false, right);
            }
            else
            {
                FillHexRun(first, last, left && first != 8, right && last != 7);
            }

            FillRun(asciiBrush, new Rect(AsciiCellX(first), y, (last - first + 1) * _asciiCellWidth, _rowHeight),
                first, last, left, right);

            first = last;
        }

        return;

        void FillHexRun(int from, int to, bool hasLeft, bool hasRight) =>
            FillRun(hexBrush, new Rect(HexCellRect(from, y).TopLeft, HexCellRect(to, y).BottomRight), from, to, hasLeft, hasRight);

        void FillRun(IBrush brush, Rect rect, int from, int to, bool hasLeft, bool hasRight)
        {
            var r = HighlightCornerRadius;
            FillRoundedRect(context, brush, rect,
                IsSet(above, from) || hasLeft ? 0 : r, IsSet(above, to) || hasRight ? 0 : r,
                IsSet(below, to) || hasRight ? 0 : r, IsSet(below, from) || hasLeft ? 0 : r);
        }
    }

    private void DrawModifiedUnderlines(DrawingContext context, long byteOffset, int bytesInLine, double y)
    {
        var doc = Document;
        if (doc is null) return;

        var modified = 0;
        for (var i = 0; i < bytesInLine; i++)
        {
            if (doc.IsByteModified(byteOffset + i)) modified |= 1 << i;
        }
        DrawCellLines(context, ModifiedUnderlineBrush, modified, y + _rowHeight - 3);
    }

    private void DrawCellLines(DrawingContext context, IBrush brush, int cells, double lineY)
    {
        for (var first = 0; first < BytesPerLine; first++)
        {
            if (!IsSet(cells, first)) continue;

            var last = first;
            while (last < BytesPerLine - 1 && IsSet(cells, last + 1)) last++;

            if (first < 8 && last >= 8)
            {
                DrawHexLine(first, 7);
                DrawHexLine(8, last);
            }
            else
            {
                DrawHexLine(first, last);
            }
            DrawLine(AsciiCellX(first), AsciiCellX(last + 1));

            first = last;
        }

        return;

        void DrawHexLine(int from, int to) => DrawLine(HexCellRect(from, 0).Left, HexCellRect(to, 0).Right);

        void DrawLine(double left, double right) =>
            context.FillRectangle(brush, new Rect(left + 2, lineY, right - left - 4, 2));
    }

    private static void FillRoundedRect(DrawingContext context, IBrush brush, Rect rect,
        double tl, double tr, double br, double bl)
    {
        if (tl <= 0 && tr <= 0 && br <= 0 && bl <= 0)
        {
            context.FillRectangle(brush, rect);
            return;
        }

        if (tl > 0 && tr > 0 && br > 0 && bl > 0)
        {
            context.DrawRectangle(brush, null, new RoundedRect(rect, tl));
            return;
        }

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            double x = rect.X, y = rect.Y, w = rect.Width, h = rect.Height;
            ctx.BeginFigure(new Point(x + tl, y), true);
            ctx.LineTo(new Point(x + w - tr, y));
            if (tr > 0) ctx.ArcTo(new Point(x + w, y + tr), new Size(tr, tr), 0, false, SweepDirection.Clockwise);
            else ctx.LineTo(new Point(x + w, y));
            ctx.LineTo(new Point(x + w, y + h - br));
            if (br > 0) ctx.ArcTo(new Point(x + w - br, y + h), new Size(br, br), 0, false, SweepDirection.Clockwise);
            else ctx.LineTo(new Point(x + w, y + h));
            ctx.LineTo(new Point(x + bl, y + h));
            if (bl > 0) ctx.ArcTo(new Point(x, y + h - bl), new Size(bl, bl), 0, false, SweepDirection.Clockwise);
            else ctx.LineTo(new Point(x, y + h));
            ctx.LineTo(new Point(x, y + tl));
            if (tl > 0) ctx.ArcTo(new Point(x + tl, y), new Size(tl, tl), 0, false, SweepDirection.Clockwise);
            else ctx.LineTo(new Point(x, y));
            ctx.EndFigure(true);
        }

        context.DrawGeometry(brush, null, geo);
    }

    private static IBrush GetStructureBrush(StructureColorMap? map, long fileOffset, byte value)
    {
        if (map is not null)
        {
            var kind = map.GetValueKind(fileOffset);
            if (kind == ValueKind.Numeric) return NumericTextBrush;
            if (kind == ValueKind.Ascii) return AsciiTextBrush;
        }
        return value == 0 ? ZeroByteBrush : TextBrush;
    }

    private void FillRowBrushes(byte[] data, int bufferOffset, long fileOffset, int bytesInLine)
    {
        var map = StructureColors;
        for (var i = 0; i < bytesInLine; i++)
            _rowBrushes[i] = GetStructureBrush(map, fileOffset + i, data[bufferOffset + i]);
    }

    private bool IsFirstOfBrush(int column)
    {
        for (var i = 0; i < column; i++)
        {
            if (ReferenceEquals(_rowBrushes[i], _rowBrushes[column])) return false;
        }
        return true;
    }

    private void DrawHexBytes(DrawingContext context, byte[] data, int bufferOffset, int bytesInLine, double y)
    {
        Span<char> chars = stackalloc char[BytesPerLine * 2];
        Span<double> xs = stackalloc double[BytesPerLine * 2];
        for (var first = 0; first < bytesInLine; first++)
        {
            if (!IsFirstOfBrush(first)) continue;

            var count = 0;
            for (var i = first; i < bytesInLine; i++)
            {
                if (!ReferenceEquals(_rowBrushes[i], _rowBrushes[first])) continue;
                var b = data[bufferOffset + i];
                var x = _hexStartX + HexCharIndex(i) * _charWidth;
                chars[count] = ToHexChar(b >> 4);
                xs[count++] = x;
                chars[count] = ToHexChar(b & 0xF);
                xs[count++] = x + _charWidth;
            }
            DrawGlyphs(context, _rowBrushes[first], chars[..count], xs[..count], y);
        }
    }

    private void DrawAscii(DrawingContext context, byte[] data, int bufferOffset, int bytesInLine, double y)
    {
        Span<char> chars = stackalloc char[BytesPerLine];
        Span<double> xs = stackalloc double[BytesPerLine];
        for (var first = 0; first < bytesInLine; first++)
        {
            if (!IsFirstOfBrush(first)) continue;

            var count = 0;
            for (var i = first; i < bytesInLine; i++)
            {
                if (!ReferenceEquals(_rowBrushes[i], _rowBrushes[first])) continue;
                chars[count] = ToAsciiChar(data[bufferOffset + i]);
                xs[count++] = AsciiCellX(i) + CellPaddingX;
            }
            DrawGlyphs(context, _rowBrushes[first], chars[..count], xs[..count], y);
        }
    }

    private void DrawAddress(DrawingContext context, long byteOffset, double y)
    {
        Span<char> chars = stackalloc char[16];
        Span<double> xs = stackalloc double[16];
        byteOffset.TryFormat(chars, out var count, _offsetFormat, CultureInfo.InvariantCulture);
        for (var k = 0; k < count; k++)
            xs[k] = CellPaddingX + k * _charWidth;
        DrawGlyphs(context, OffsetBrush, chars[..count], xs[..count], y);
    }

    // Glyph runs with precomputed glyph indices skip text shaping, which is too slow to run for every row each frame
    private void DrawGlyphs(DrawingContext context, IBrush brush, ReadOnlySpan<char> chars, ReadOnlySpan<double> xs, double y)
    {
        var glyphs = new GlyphInfo[chars.Length];
        for (var k = 0; k < chars.Length; k++)
        {
            var advance = k + 1 < chars.Length ? xs[k + 1] - xs[k] : _charWidth;
            glyphs[k] = new GlyphInfo(_glyphIndices[chars[k]], k, advance);
        }

        using var run = new GlyphRun(MonospaceTypeface.GlyphTypeface, FontSize, chars.ToArray(), glyphs,
            new Point(xs[0], y + _baseline));
        context.DrawGlyphRun(brush, run);
    }

    // Reads up to Utf8TextDecoder.Lookaround bytes on each side so characters crossing the range are recognized
    internal void DecodeTextCells(long offset, int count, Span<TextCell> cells)
    {
        cells = cells[..count];
        var buffer = Buffer;
        if (buffer is null || count == 0) return;

        var from = Math.Max(0, offset - Utf8TextDecoder.Lookaround);
        var to = Math.Min(buffer.Length, offset + count + Utf8TextDecoder.Lookaround);
        var length = (int)(to - from);
        var bytes = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            buffer.ReadBytes(from, bytes, 0, length);
            Utf8TextDecoder.Decode(bytes.AsSpan(0, length), (int)(offset - from), cells);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }

    private void DrawUtf8Text(DrawingContext context, ReadOnlySpan<TextCell> row, double y)
    {
        Span<TextColumnItem> items = stackalloc TextColumnItem[BytesPerLine * 2];
        items = items[..TextColumnLayout.Layout(row, CanDrawTextColumnCodePoint, items)];

        var glyphs = _rowTextGlyphs;
        var glyphCount = 0;
        foreach (var item in items)
        {
            var cellX = AsciiCellX(item.Column);
            switch (item.Kind)
            {
                case TextColumnItemKind.Underline:
                    context.FillRectangle(UnderlineBrush, new Rect(
                        cellX + 2, y + _lineHeight, item.Span * _asciiCellWidth - 4, 1));
                    break;
                case TextColumnItemKind.Dot:
                    glyphs[glyphCount++] = new TextColumnGlyph(MonospaceTypeface.GlyphTypeface,
                        _rowBrushes[item.Column], _glyphIndices['.'], '.', cellX + CellPaddingX);
                    break;
                case TextColumnItemKind.Glyph when item.Span == 1 && item.CodePoint < 0x80:
                    glyphs[glyphCount++] = new TextColumnGlyph(MonospaceTypeface.GlyphTypeface,
                        _rowBrushes[item.Column], _glyphIndices[item.CodePoint], item.CodePoint, cellX + CellPaddingX);
                    break;
                case TextColumnItemKind.Glyph:
                    TextColumnGlyphs.Value.TryResolve(item.CodePoint, out var font, out var glyph, out var advance);
                    glyphs[glyphCount++] = new TextColumnGlyph(font!, _rowBrushes[item.Column], glyph, item.CodePoint,
                        cellX + (item.Span * _asciiCellWidth - advance) / 2);
                    break;
            }
        }

        Span<bool> drawn = stackalloc bool[glyphCount];
        Span<int> run = stackalloc int[glyphCount];
        for (var first = 0; first < glyphCount; first++)
        {
            if (drawn[first]) continue;

            var count = 0;
            for (var i = first; i < glyphCount; i++)
            {
                if (drawn[i] || !ReferenceEquals(glyphs[i].Font, glyphs[first].Font)
                    || !ReferenceEquals(glyphs[i].Brush, glyphs[first].Brush)) continue;
                drawn[i] = true;
                run[count++] = i;
            }
            DrawTextColumnRun(context, glyphs, run[..count], y);
        }
    }

    private void DrawTextColumnRun(DrawingContext context, TextColumnGlyph[] glyphs, ReadOnlySpan<int> run, double y)
    {
        Span<char> chars = stackalloc char[run.Length * 2];
        var charCount = 0;
        var infos = new GlyphInfo[run.Length];
        for (var k = 0; k < run.Length; k++)
        {
            var glyph = glyphs[run[k]];
            var advance = k + 1 < run.Length ? glyphs[run[k + 1]].X - glyph.X : _charWidth;
            infos[k] = new GlyphInfo(glyph.Glyph, charCount, advance);
            charCount += new Rune(glyph.CodePoint).EncodeToUtf16(chars[charCount..]);
        }

        var first = glyphs[run[0]];
        using var glyphRun = new GlyphRun(first.Font, FontSize, chars[..charCount].ToArray(), infos,
            new Point(first.X, y + _baseline));
        context.DrawGlyphRun(first.Brush, glyphRun);
    }

    private static double GlyphAdvance(GlyphTypeface font, ushort glyph) =>
        font.TryGetHorizontalGlyphAdvance(glyph, out var advance)
            ? advance * FontSize / font.Metrics.DesignEmHeight
            : 0;

    private static FallbackGlyphResolver<GlyphTypeface> CreateTextColumnGlyphs()
    {
        var fonts = new List<GlyphTypeface> { MonospaceTypeface.GlyphTypeface };
        foreach (var name in TextColumnFonts.FallbackFamilyNames)
        {
            if (FontManager.Current.TryGetGlyphTypeface(new Typeface(name), out var font))
                fonts.Add(font);
        }

        return new FallbackGlyphResolver<GlyphTypeface>(fonts,
            (font, codePoint) => font.CharacterToGlyphMap.GetGlyph(codePoint),
            GlyphAdvance,
            ScriptSamples.AskFirst(codePoint => FontManager.Current.TryMatchCharacter(codePoint, FontStyle.Normal,
                FontWeight.Normal, FontStretch.Normal, null, TextColumnFonts.FallbackCulture, out var typeface)
                ? OpenMatchedFont(typeface)
                : null));
    }

    // Avalonia can match a font by a name that it then fails to open, such as "DIN Condensed" on macOS
    internal static GlyphTypeface? OpenMatchedFont(Typeface typeface) =>
        FontManager.Current.TryGetGlyphTypeface(typeface, out var font) ||
        FontManager.Current.SystemFonts.TryGetNearestMatch(
            typeface.FontFamily.Name, typeface.Style, typeface.Weight, typeface.Stretch, out font)
            ? font
            : null;

    private readonly record struct TextColumnGlyph(GlyphTypeface Font, IBrush Brush, ushort Glyph, int CodePoint, double X);

    private static char ToAsciiChar(byte b) => b is >= 0x20 and <= 0x7E ? (char)b : '.';

    private static ushort[] BuildGlyphIndices()
    {
        var map = MonospaceTypeface.GlyphTypeface.CharacterToGlyphMap;
        var glyphs = new ushort[0x7F];
        for (var c = 0x20; c < glyphs.Length; c++)
            glyphs[c] = map.GetGlyph(c);
        return glyphs;
    }

    private static char ToHexChar(int nibble) =>
        (char)(nibble < 10 ? '0' + nibble : 'A' + nibble - 10);

    private static int FindFirstMatchInRange(long[] offsets, long rangeStart)
    {
        var lo = 0;
        var hi = offsets.Length;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (offsets[mid] < rangeStart)
                lo = mid + 1;
            else
                hi = mid;
        }
        return lo;
    }
}
