using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using System;
using System.Buffers;
using ZeroIchi.Models;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.FileStructure;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Controls;

public sealed partial class HexViewControl : Control, ILogicalScrollable
{
    public static readonly StyledProperty<BinaryDocument?> DocumentProperty =
        AvaloniaProperty.Register<HexViewControl, BinaryDocument?>(nameof(Document));

    public static readonly StyledProperty<int> DataVersionProperty =
        AvaloniaProperty.Register<HexViewControl, int>(nameof(DataVersion));

    public static readonly StyledProperty<long> CursorPositionProperty =
        AvaloniaProperty.Register<HexViewControl, long>(nameof(CursorPosition), defaultValue: 0,
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<long> SelectionStartProperty =
        AvaloniaProperty.Register<HexViewControl, long>(nameof(SelectionStart), defaultValue: 0,
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<long> SelectionLengthProperty =
        AvaloniaProperty.Register<HexViewControl, long>(nameof(SelectionLength), defaultValue: 0,
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<long[]> SearchMatchOffsetsProperty =
        AvaloniaProperty.Register<HexViewControl, long[]>(nameof(SearchMatchOffsets), defaultValue: []);

    public static readonly StyledProperty<int> SearchMatchLengthProperty =
        AvaloniaProperty.Register<HexViewControl, int>(nameof(SearchMatchLength), defaultValue: 0);

    public static readonly StyledProperty<long> CurrentSearchMatchOffsetProperty =
        AvaloniaProperty.Register<HexViewControl, long>(nameof(CurrentSearchMatchOffset), defaultValue: -1);

    public static readonly StyledProperty<StructureColorMap?> StructureColorsProperty =
        AvaloniaProperty.Register<HexViewControl, StructureColorMap?>(nameof(StructureColors));

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<HexViewControl, bool>(nameof(IsReadOnly));

    public static readonly StyledProperty<bool> IsInsertModeProperty =
        AvaloniaProperty.Register<HexViewControl, bool>(nameof(IsInsertMode));

    public static readonly StyledProperty<TextColumnEncoding> TextEncodingProperty =
        AvaloniaProperty.Register<HexViewControl, TextColumnEncoding>(nameof(TextEncoding));

    public static readonly StyledProperty<bool> IsUtf16ShiftedProperty =
        AvaloniaProperty.Register<HexViewControl, bool>(nameof(IsUtf16Shifted));

    public static readonly StyledProperty<int> BytesPerLineProperty =
        AvaloniaProperty.Register<HexViewControl, int>(nameof(BytesPerLine), defaultValue: DefaultBytesPerLine,
            validate: value => value is >= 1 and <= MaxBytesPerLine);

    public static readonly StyledProperty<double> FontSizeProperty =
        AvaloniaProperty.Register<HexViewControl, double>(nameof(FontSize), defaultValue: EditorFontSize.Default,
            validate: value => value is >= EditorFontSize.Min and <= EditorFontSize.Max);

    public static readonly RoutedEvent<ByteModifiedEventArgs> ByteModifiedEvent =
        RoutedEvent.Register<HexViewControl, ByteModifiedEventArgs>(nameof(ByteModified), RoutingStrategies.Bubble);

    public static readonly RoutedEvent<BytesDeletedEventArgs> BytesDeletedEvent =
        RoutedEvent.Register<HexViewControl, BytesDeletedEventArgs>(nameof(BytesDeleted), RoutingStrategies.Bubble);

    internal const int MaxBytesPerLine = 64;
    private const int DefaultBytesPerLine = 16;
    private const int BytesPerGroup = 8;
    private const int HexCharsPerGroup = BytesPerGroup * 3 + 1;
    private const string MonoFontFamily = "fonts:App#Roboto Mono";
    private const double CellPaddingX = 4;
    private const double CellPaddingY = 2;
    private const double HighlightCornerRadius = 4;

    private const double ColumnGap = 16;

    private static readonly Typeface MonospaceTypeface = new(MonoFontFamily);
    private static readonly IBrush OffsetBrush = new SolidColorBrush(Color.FromRgb(0xB0, 0xB0, 0xB0)).ToImmutable();
    private static readonly IBrush TextBrush = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD4)).ToImmutable();
    private static readonly IBrush CursorBgBrush = new SolidColorBrush(Color.FromRgb(0x26, 0x4F, 0x78)).ToImmutable();
    private static readonly IBrush SelectionBgBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x26, 0x4F, 0x78)).ToImmutable();
    private static readonly IBrush ModifiedUnderlineBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0x4F)).ToImmutable();
    private static readonly IBrush HoverBgBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)).ToImmutable();
    private static readonly IBrush SearchMatchBrush = new SolidColorBrush(Color.FromRgb(0x68, 0x52, 0x21)).ToImmutable();
    private static readonly IBrush SearchMatchLineBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xDC, 0x58)).ToImmutable();
    private static readonly IBrush SearchMatchTextBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x90)).ToImmutable();
    private static readonly IBrush NumericTextBrush = new SolidColorBrush(Color.Parse("#B5CEA8")).ToImmutable();
    private static readonly IBrush AsciiTextBrush = new SolidColorBrush(Color.Parse("#CE9178")).ToImmutable();
    private static readonly IBrush ZeroByteBrush = new SolidColorBrush(Color.Parse("#606060")).ToImmutable();
    private static readonly ImmutablePen HeaderSeparatorPen = new(new SolidColorBrush(Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF)).ToImmutable());

    static HexViewControl()
    {
        AffectsRender<HexViewControl>(DocumentProperty, DataVersionProperty, CursorPositionProperty,
            SelectionStartProperty, SelectionLengthProperty,
            SearchMatchOffsetsProperty, SearchMatchLengthProperty, CurrentSearchMatchOffsetProperty,
            StructureColorsProperty, TextEncodingProperty, IsUtf16ShiftedProperty, BytesPerLineProperty, FontSizeProperty);
        AffectsMeasure<HexViewControl>(DocumentProperty, DataVersionProperty, BytesPerLineProperty, FontSizeProperty);
    }

    private int _bytesPerLine = DefaultBytesPerLine;
    private double _fontSize = EditorFontSize.Default;
    private double _charWidth;
    private int _offsetChars = 8;
    private string _offsetFormat = "X8";
    private double _lineHeight;
    private double _rowHeight;
    private double _dataTop;
    private double _hexStartX;
    private double _hexEndX;
    private double _asciiStartX;
    private double _asciiCellWidth;
    private double _baseline;
    private ushort[] _glyphIndices = [];
    private readonly IBrush[] _rowBrushes = new IBrush[MaxBytesPerLine];
    private readonly TextColumnGlyph[] _rowTextGlyphs = new TextColumnGlyph[MaxBytesPerLine];
    private bool _metricsValid;

    private Vector _scrollOffset;
    private Size _scrollExtent;
    private Size _scrollViewport;
    private bool _isDragging;
    private bool _editingHighNibble;
    private bool _highNibbleInserted;
    private bool _ignoreTextInput;
    private HexViewPane _activePane;

    internal HexViewPane ActivePane => _activePane;

    internal double AsciiStartX
    {
        get
        {
            EnsureMetrics();
            return _asciiStartX;
        }
    }
    internal long HoveredByteIndex { get; private set; } = -1;
    private Avalonia.Threading.DispatcherTimer? _autoScrollTimer;
    private Point _lastPointerPosition;

    public HexViewControl()
    {
        Focusable = true;
        ClipToBounds = true;
        _canDrawTextColumnCodePoint = codePoint => _textColumnGlyphs.Value.TryResolve(codePoint, out _, out _, out _);
    }

    public BinaryDocument? Document
    {
        get => GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    public int DataVersion
    {
        get => GetValue(DataVersionProperty);
        set => SetValue(DataVersionProperty, value);
    }

    private ByteBuffer? Buffer => Document?.Buffer;

    public long CursorPosition
    {
        get => GetValue(CursorPositionProperty);
        set => SetValue(CursorPositionProperty, value);
    }

    public long SelectionStart
    {
        get => GetValue(SelectionStartProperty);
        set => SetValue(SelectionStartProperty, value);
    }

    public long SelectionLength
    {
        get => GetValue(SelectionLengthProperty);
        set => SetValue(SelectionLengthProperty, value);
    }

    public long[] SearchMatchOffsets
    {
        get => GetValue(SearchMatchOffsetsProperty);
        set => SetValue(SearchMatchOffsetsProperty, value);
    }

    public int SearchMatchLength
    {
        get => GetValue(SearchMatchLengthProperty);
        set => SetValue(SearchMatchLengthProperty, value);
    }

    public long CurrentSearchMatchOffset
    {
        get => GetValue(CurrentSearchMatchOffsetProperty);
        set => SetValue(CurrentSearchMatchOffsetProperty, value);
    }

    public StructureColorMap? StructureColors
    {
        get => GetValue(StructureColorsProperty);
        set => SetValue(StructureColorsProperty, value);
    }

    internal bool UsesMacKeys { get; set; }

    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public bool IsInsertMode
    {
        get => GetValue(IsInsertModeProperty);
        set => SetValue(IsInsertModeProperty, value);
    }

    public TextColumnEncoding TextEncoding
    {
        get => GetValue(TextEncodingProperty);
        set => SetValue(TextEncodingProperty, value);
    }

    public bool IsUtf16Shifted
    {
        get => GetValue(IsUtf16ShiftedProperty);
        set => SetValue(IsUtf16ShiftedProperty, value);
    }

    public int BytesPerLine
    {
        get => GetValue(BytesPerLineProperty);
        set => SetValue(BytesPerLineProperty, value);
    }

    public double FontSize
    {
        get => GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public event EventHandler<ByteModifiedEventArgs>? ByteModified
    {
        add => AddHandler(ByteModifiedEvent, value);
        remove => RemoveHandler(ByteModifiedEvent, value);
    }

    public event EventHandler<BytesDeletedEventArgs>? BytesDeleted
    {
        add => AddHandler(BytesDeletedEvent, value);
        remove => RemoveHandler(BytesDeletedEvent, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == DocumentProperty)
        {
            CursorPosition = 0;
            SelectionStart = 0;
            SelectionLength = 0;
            _editingHighNibble = false;
            _activePane = HexViewPane.Hex;
            _scrollOffset = default;
            _metricsValid = false;
            InvalidateScrollable();
        }
        else if (change.Property == BytesPerLineProperty)
        {
            OnBytesPerLineChanged(change.GetOldValue<int>(), change.GetNewValue<int>());
        }
        else if (change.Property == FontSizeProperty)
        {
            OnFontSizeChanged(change.GetNewValue<double>());
        }
        else if (change.Property == DataVersionProperty)
        {
            _editingHighNibble = false;
            _metricsValid = false;
            UpdateScrollExtent();
            InvalidateScrollable();
        }
        else if (change.Property == CursorPositionProperty)
        {
            _editingHighNibble = false;
            EnsureCursorVisible();
        }
        else if (change.Property == CurrentSearchMatchOffsetProperty)
        {
            EnsureCursorVisible();
        }
        else if (change.Property == IsReadOnlyProperty || change.Property == IsInsertModeProperty)
        {
            _editingHighNibble = false;
        }
    }

    private void OnBytesPerLineChanged(int oldValue, int newValue)
    {
        _bytesPerLine = newValue;
        _metricsValid = false;
        UpdateScrollExtent();

        var isCursorRowVisible = IsCursorRowVisibleAt(oldValue);
        var anchor = isCursorRowVisible ? CursorPosition : (long)(_scrollOffset.Y / _rowHeight) * oldValue;
        var offset = _scrollOffset.WithY(
            _scrollOffset.Y + (anchor / newValue - anchor / oldValue) * _rowHeight);

        ScrollAfterLayout(offset, isCursorRowVisible, keepCursorColumnVisible: true);
    }

    private void OnFontSizeChanged(double newValue)
    {
        EnsureMetrics();
        var oldCharWidth = _charWidth;
        var oldRowHeight = _rowHeight;
        var isCursorRowVisible = IsCursorRowVisibleAt(_bytesPerLine);
        var isCursorColumnVisible = GetCursorColumnScrollX() == _scrollOffset.X;

        _fontSize = newValue;
        _metricsValid = false;
        UpdateScrollExtent();

        var x = _scrollOffset.X / oldCharWidth * _charWidth;
        var y = isCursorRowVisible
            ? _scrollOffset.Y + CursorPosition / _bytesPerLine * (_rowHeight - oldRowHeight)
            : _scrollOffset.Y / oldRowHeight * _rowHeight;

        ScrollAfterLayout(new Vector(x, y), isCursorRowVisible, isCursorColumnVisible);
    }

    private void ScrollAfterLayout(Vector offset, bool keepCursorRowVisible, bool keepCursorColumnVisible)
    {
        // The ScrollViewer clamps the old offset to the new extent and writes it back, so the new offset is set last
        InvalidateScrollable();
        InvalidateMeasure();
        UpdateLayout();
        ((IScrollable)this).Offset = offset;
        if (keepCursorRowVisible)
        {
            if (keepCursorColumnVisible)
                EnsureCursorVisible();
            else
                ScrollToCursorRow();
        }

        UpdateHover();
    }

    internal static int OffsetCharsFor(long length)
    {
        var digits = 1;
        for (var v = length; v >= 16; v >>= 4) digits++;
        return Math.Clamp((digits + 1) / 2 * 2, 8, 16);
    }

    private void EnsureMetrics()
    {
        if (_metricsValid) return;

        var formatted = new FormattedText("0", System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, MonospaceTypeface, _fontSize, Brushes.White);
        _charWidth = formatted.Width;
        _lineHeight = Math.Ceiling(formatted.Height);
        _baseline = formatted.Baseline;
        if (_glyphIndices.Length == 0) _glyphIndices = BuildGlyphIndices();
        _rowHeight = _lineHeight + 2 * CellPaddingY;
        _dataTop = _rowHeight + ColumnGap - 2 * CellPaddingX;
        _offsetChars = OffsetCharsFor(Buffer?.Length ?? 0);
        _offsetFormat = "X" + _offsetChars;
        _hexStartX = CellPaddingX + _offsetChars * _charWidth + ColumnGap;
        _hexEndX = _hexStartX + (_bytesPerLine * 3 + (_bytesPerLine - 1) / BytesPerGroup) * _charWidth;
        _asciiStartX = _hexEndX + ColumnGap;
        _asciiCellWidth = _charWidth + 2 * CellPaddingX;
        _metricsValid = true;
    }

    private long TotalLines => Buffer is { } b ? b.Length / _bytesPerLine + 1 : 0;

    private double ContentLeft => _hexStartX - CellPaddingX;
    private double AsciiCellX(int i) => _asciiStartX + i * _asciiCellWidth;
    private double TotalWidth => AsciiCellX(_bytesPerLine);

    private static int HexCharIndex(int byteInLine) => byteInLine * 3 + byteInLine / BytesPerGroup;

    private Rect HexCellRect(int byteInLine, double y) =>
        new(_hexStartX + HexCharIndex(byteInLine) * _charWidth - CellPaddingX, y, 2 * _charWidth + 2 * CellPaddingX, _rowHeight);

    private void UpdateScrollExtent()
    {
        EnsureMetrics();
        _scrollExtent = new Size(TotalWidth, TotalLines * _rowHeight + _dataTop);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        UpdateScrollExtent();
        return new Size(_scrollExtent.Width, 0);
    }

    // The viewport is not set during measure, when a panel ignores a scroll bar appearing or disappearing
    protected override Size ArrangeOverride(Size finalSize)
    {
        _scrollViewport = finalSize;
        InvalidateScrollable();
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        EnsureMetrics();

        // Draw a transparent background so the control receives pointer events
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        var separatorY = Math.Floor((_rowHeight + _dataTop) / 2) - 0.5;
        context.DrawLine(HeaderSeparatorPen, new Point(0, separatorY), new Point(Bounds.Width, separatorY));

        var buffer = Buffer;
        var dataLength = buffer?.Length ?? 0;
        var dataTop = _dataTop;
        var firstLine = Math.Max(0, (long)(_scrollOffset.Y / _rowHeight));
        var visibleLineCount = (int)((Bounds.Height - dataTop) / _rowHeight) + 2;
        var lastLine = buffer is null ? 0 : Math.Min(dataLength / _bytesPerLine + 1, firstLine + visibleLineCount);

        var selStart = SelectionStart;
        var selEnd = selStart + SelectionLength;

        var contentLeft = ContentLeft;
        using (context.PushClip(new Rect(contentLeft, 0, Bounds.Width - contentLeft, Bounds.Height)))
        using (context.PushTransform(Matrix.CreateTranslation(-_scrollOffset.X, 0)))
        {
            DrawHeader(context);

            if (buffer is not null)
            {
                var visibleBytes = (int)((lastLine - firstLine) * _bytesPerLine);
                var rentedBuffer = ArrayPool<byte>.Shared.Rent(visibleBytes);
                TextCell[]? textCells = null;
                try
                {
                    var startOffset = firstLine * _bytesPerLine;
                    var bytesToRead = (int)Math.Min(visibleBytes, dataLength - startOffset);
                    if (bytesToRead > 0)
                        buffer.ReadBytes(startOffset, rentedBuffer, 0, bytesToRead);
                    if (TextEncoding != TextColumnEncoding.Ascii && bytesToRead > 0)
                    {
                        textCells = ArrayPool<TextCell>.Shared.Rent(bytesToRead);
                        DecodeTextCells(startOffset, bytesToRead, textCells);
                    }

                    using (context.PushClip(new Rect(_scrollOffset.X + contentLeft, dataTop,
                        Bounds.Width - contentLeft, Bounds.Height - dataTop)))
                    {
                        for (var line = firstLine; line < lastLine; line++)
                        {
                            var y = dataTop + line * _rowHeight - _scrollOffset.Y;
                            var byteOffset = line * _bytesPerLine;
                            var bytesInLine = (int)Math.Max(0, Math.Min(_bytesPerLine, dataLength - byteOffset));

                            DrawContentHighlights(context, byteOffset, bytesInLine, y, selStart, selEnd);
                            var textY = y + CellPaddingY;
                            if (bytesInLine > 0)
                            {
                                var bufferOffset = (int)(byteOffset - startOffset);
                                FillRowBrushes(rentedBuffer, bufferOffset, byteOffset, bytesInLine);
                                DrawHexBytes(context, rentedBuffer, bufferOffset, bytesInLine, textY);
                                if (textCells is not null)
                                    DrawDecodedText(context, textCells.AsSpan(bufferOffset, bytesInLine), textY);
                                else
                                    DrawAscii(context, rentedBuffer, bufferOffset, bytesInLine, textY);
                                DrawModifiedUnderlines(context, byteOffset, bytesInLine, y);
                            }
                        }
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(rentedBuffer);
                    if (textCells is not null)
                        ArrayPool<TextCell>.Shared.Return(textCells);
                }
            }
        }

        using (context.PushClip(new Rect(0, dataTop, contentLeft, Bounds.Height - dataTop)))
        {
            for (var line = firstLine; line < lastLine; line++)
            {
                var y = dataTop + line * _rowHeight - _scrollOffset.Y;
                var byteOffset = line * _bytesPerLine;

                DrawAddressHighlight(context, byteOffset, y, selStart, selEnd, dataLength);
                DrawAddress(context, byteOffset, y + CellPaddingY);
            }
        }
    }

    internal bool IsCursorRowVisible
    {
        get
        {
            EnsureMetrics();
            return IsCursorRowVisibleAt(_bytesPerLine);
        }
    }

    private bool IsCursorRowVisibleAt(int bytesPerLine)
    {
        var top = CursorPosition / bytesPerLine * _rowHeight - _scrollOffset.Y;
        return top >= 0 && top < _scrollViewport.Height - _dataTop;
    }

    internal void ScrollToCursorRow()
    {
        EnsureMetrics();

        var y = GetCursorRowScrollY();
        if (y != _scrollOffset.Y)
            ((IScrollable)this).Offset = _scrollOffset.WithY(y);
    }

    private double GetCursorRowScrollY()
    {
        var y = _scrollOffset.Y;
        var cursorY = CursorPosition / _bytesPerLine * _rowHeight;
        var viewHeight = _scrollViewport.Height - _dataTop;

        if (cursorY < y)
            return cursorY;
        return cursorY + _rowHeight > y + viewHeight ? cursorY + _rowHeight - viewHeight : y;
    }

    private double GetCursorColumnScrollX()
    {
        var x = _scrollOffset.X;
        var column = (int)(CursorPosition % _bytesPerLine);
        var (cellLeft, cellRight) = _activePane == HexViewPane.Ascii
            ? (AsciiCellX(column), AsciiCellX(column) + _asciiCellWidth)
            : (HexCellRect(column, 0).Left, HexCellRect(column, 0).Right);
        var viewLeft = x + ContentLeft;
        var viewRight = x + _scrollViewport.Width;

        if (cellLeft < viewLeft)
            return cellLeft - ContentLeft;
        return cellRight > viewRight ? cellRight - _scrollViewport.Width : x;
    }

    private void EnsureCursorVisible()
    {
        EnsureMetrics();

        var offset = new Vector(GetCursorColumnScrollX(), GetCursorRowScrollY());
        if (offset != _scrollOffset)
            ((IScrollable)this).Offset = offset;
    }

    public event EventHandler? ScrollInvalidated;

    private bool _canHorizontallyScroll;
    private bool _canVerticallyScroll;

    bool IScrollable.CanHorizontallyScroll => _canHorizontallyScroll;
    bool IScrollable.CanVerticallyScroll => _canVerticallyScroll;

    bool ILogicalScrollable.CanHorizontallyScroll
    {
        get => _canHorizontallyScroll;
        set => _canHorizontallyScroll = value;
    }

    bool ILogicalScrollable.CanVerticallyScroll
    {
        get => _canVerticallyScroll;
        set => _canVerticallyScroll = value;
    }

    bool ILogicalScrollable.IsLogicalScrollEnabled => true;
    Size ILogicalScrollable.ScrollSize => new(_charWidth * 4, _rowHeight);
    Size ILogicalScrollable.PageScrollSize => new(_scrollViewport.Width, Math.Max(_rowHeight, _scrollViewport.Height - _rowHeight * 2));
    Size IScrollable.Extent => _scrollExtent;
    Size IScrollable.Viewport => _scrollViewport;

    Vector IScrollable.Offset
    {
        get => _scrollOffset;
        set
        {
            var maxX = Math.Max(0, _scrollExtent.Width - _scrollViewport.Width);
            var maxY = Math.Max(0, _scrollExtent.Height - _scrollViewport.Height);
            var clamped = new Vector(
                Math.Clamp(value.X, 0, maxX),
                Math.Clamp(value.Y, 0, maxY));

            if (_scrollOffset == clamped) return;
            _scrollOffset = clamped;
            UpdateHover();
            InvalidateVisual();
            InvalidateScrollable();
        }
    }

    bool ILogicalScrollable.BringIntoView(Control target, Rect targetRect) => false;
    Control? ILogicalScrollable.GetControlInDirection(NavigationDirection direction, Control? from) => null;
    void ILogicalScrollable.RaiseScrollInvalidated(EventArgs e) => ScrollInvalidated?.Invoke(this, e);

    private void InvalidateScrollable() => ScrollInvalidated?.Invoke(this, EventArgs.Empty);
}
