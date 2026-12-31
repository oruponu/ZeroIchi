using Avalonia;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using System;
using ZeroIchi.Models;

namespace ZeroIchi.Controls;

public partial class HexViewControl
{
    private readonly WheelStepCounter _zoomSteps = new();

    private int HitTestColumn(double x)
    {
        if (x >= _asciiStartX && x < AsciiCellX(_bytesPerLine))
            return Math.Clamp((int)((x - _asciiStartX) / _asciiCellWidth), 0, _bytesPerLine - 1);

        if (x >= _hexStartX && x < _hexEndX)
        {
            var relChar = (x - _hexStartX) / _charWidth;
            var group = (int)(relChar / HexCharsPerGroup);
            var byteInGroup = Math.Min(BytesPerGroup - 1, (int)((relChar - group * HexCharsPerGroup) / 3));
            return Math.Clamp(group * BytesPerGroup + byteInGroup, 0, _bytesPerLine - 1);
        }

        return -1;
    }

    // The address column stays in place over the horizontally scrolled content
    private double ToContentX(double x) => x < ContentLeft ? 0 : x + _scrollOffset.X;

    private long HitTestByte(Point point)
    {
        EnsureMetrics();

        var buffer = Buffer;
        if (buffer is null || point.Y < _dataTop) return -1;

        var line = (long)((point.Y - _dataTop + _scrollOffset.Y) / _rowHeight);
        if (line < 0 || line >= TotalLines) return -1;

        var byteInLine = HitTestColumn(ToContentX(point.X));
        if (byteInLine < 0) return -1;

        return Math.Min(line * _bytesPerLine + byteInLine, buffer.Length);
    }

    private long HitTestByteDrag(Point point)
    {
        EnsureMetrics();

        var buffer = Buffer;
        if (buffer is null || buffer.Length == 0) return -1;

        var line = (long)((point.Y - _dataTop + _scrollOffset.Y) / _rowHeight);
        line = Math.Clamp(line, 0, TotalLines - 1);

        var x = ToContentX(point.X);
        var byteInLine = HitTestColumn(x);
        if (byteInLine < 0)
            byteInLine = x < _hexStartX ? 0 : _bytesPerLine - 1;

        return Math.Min(line * _bytesPerLine + byteInLine, buffer.Length);
    }

    private void StartAutoScroll()
    {
        if (_autoScrollTimer != null) return;
        _autoScrollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _autoScrollTimer.Tick += OnAutoScrollTick;
        _autoScrollTimer.Start();
    }

    private void StopAutoScroll()
    {
        if (_autoScrollTimer == null) return;
        _autoScrollTimer.Stop();
        _autoScrollTimer.Tick -= OnAutoScrollTick;
        _autoScrollTimer = null;
    }

    private void OnAutoScrollTick(object? sender, EventArgs e)
    {
        if (!_isDragging) { StopAutoScroll(); return; }
        UpdateDragSelection();
    }

    private void UpdateDragSelection()
    {
        var byteIndex = HitTestByteDrag(_lastPointerPosition);
        if (byteIndex < 0) return;
        UpdateSelection(SelectionAnchor, byteIndex);
        EnsureCursorVisible();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (e.KeyModifiers != (UsesMacKeys ? KeyModifiers.Meta : KeyModifiers.Control))
        {
            _zoomSteps.Reset();
            base.OnPointerWheelChanged(e);
            return;
        }

        e.Handled = true;
        if (e.IsInertial || e.Delta.Y == 0) return;

        // macOS reports a mouse wheel in lines that grow with the speed, so the number of notches is unknown
        var notches = IsWheelInLines(e) ? Math.Sign(e.Delta.Y) : e.Delta.Y;
        FontSize = EditorFontSize.Change(FontSize, _zoomSteps.Add(notches));

        if (FontSize == (notches > 0 ? EditorFontSize.Max : EditorFontSize.Min))
            _zoomSteps.Reset();
    }

    // On macOS, Avalonia 12.2.2 can report lines as Pixels, but its Delta is 1/5 of the lines and 1/50 of the pixels
    private static bool IsWheelInLines(PointerWheelEventArgs e)
    {
        var info = e.PlatformDeltaInfo;
        return info.Unit == PointerWheelPlatformDeltaUnit.Lines ||
               (info.Format == KnownPointerWheelPlatformDeltaFormats.MacOS &&
                Math.Abs(info.Value.Y) < 10 * Math.Abs(e.Delta.Y));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();

        var point = e.GetPosition(this);
        var byteIndex = HitTestByte(point);
        if (byteIndex < 0) return;

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        _editingHighNibble = false;
        _activePane = ToContentX(point.X) >= _asciiStartX ? HexViewPane.Ascii : HexViewPane.Hex;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            UpdateSelection(SelectionAnchor, byteIndex);
        }
        else
        {
            CursorPosition = byteIndex;
            SelectionStart = byteIndex;
            SelectionLength = Buffer is { } b && byteIndex < b.Length ? 1 : 0;
        }

        EnsureCursorVisible();
        InvalidateVisual();

        _isDragging = true;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        var pos = e.GetPosition(this);
        _lastPointerPosition = pos;

        if (_isDragging)
        {
            UpdateDragSelection();

            if (pos.Y < _dataTop || pos.Y > Bounds.Height)
                StartAutoScroll();
            else
                StopAutoScroll();

            e.Handled = true;
            return;
        }

        UpdateHover();
    }

    private void UpdateHover()
    {
        var newHover = IsPointerOver ? HitTestByte(_lastPointerPosition) : -1;
        if (newHover != HoveredByteIndex)
        {
            HoveredByteIndex = newHover;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        if (HoveredByteIndex >= 0)
        {
            HoveredByteIndex = -1;
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (!_isDragging) return;

        EndDrag();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    private void EndDrag()
    {
        StopAutoScroll();
        _isDragging = false;
    }

    private long SelectionAnchor => GetSelectionAnchor(CursorPosition, SelectionStart, SelectionLength);

    internal static long GetSelectionAnchor(long cursorPosition, long selectionStart, long selectionLength)
    {
        if (selectionLength <= 0) return cursorPosition;
        var selectionEnd = selectionStart + selectionLength - 1;
        return cursorPosition == selectionStart ? selectionEnd : selectionStart;
    }

    private void UpdateSelection(long anchor, long current)
    {
        CursorPosition = current;
        (SelectionStart, SelectionLength) = GetSelectionRange(anchor, current, Buffer?.Length ?? 0);
    }

    internal static (long Start, long Length) GetSelectionRange(long anchor, long current, long dataLength)
    {
        var start = Math.Min(anchor, current);
        var end = Math.Min(Math.Max(anchor, current), dataLength - 1);
        return (start, Math.Max(0, end - start + 1));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // macOS raises text input for the key even while Command or Control is held
        _ignoreTextInput = IsShortcutModifier(e.KeyModifiers);
        EnsureMetrics();

        var buffer = Buffer;
        if (buffer is null) return;

        var ctrl = e.KeyModifiers.HasFlag(UsesMacKeys ? KeyModifiers.Meta : KeyModifiers.Control);
        var dataLength = buffer.Length;
        var maxIndex = dataLength;
        var newPos = CursorPosition;
        var visibleLines = (int)((Bounds.Height - _dataTop) / _rowHeight);
        var lineStart = newPos - newPos % _bytesPerLine;

        switch (e.Key)
        {
            case Key.Left when UsesMacKeys && ctrl:
                newPos = lineStart;
                break;
            case Key.Right when UsesMacKeys && ctrl:
                newPos = Math.Min(maxIndex, lineStart + _bytesPerLine - 1);
                break;
            case Key.Up when UsesMacKeys && ctrl:
                newPos = 0;
                break;
            case Key.Down when UsesMacKeys && ctrl:
                newPos = maxIndex;
                break;
            case Key.Left:
                newPos = Math.Max(0, newPos - 1);
                break;
            case Key.Right:
                newPos = Math.Min(maxIndex, newPos + 1);
                break;
            case Key.Up:
                newPos = Math.Max(0, newPos - _bytesPerLine);
                break;
            case Key.Down:
                newPos = Math.Min(maxIndex, newPos + _bytesPerLine);
                break;
            case Key.Home:
                newPos = ctrl ? 0 : newPos - newPos % _bytesPerLine;
                break;
            case Key.End:
                newPos = ctrl ? maxIndex : Math.Min(maxIndex, newPos - newPos % _bytesPerLine + _bytesPerLine - 1);
                break;
            case Key.PageUp:
                newPos = Math.Max(0, newPos - visibleLines * _bytesPerLine);
                break;
            case Key.PageDown:
                newPos = Math.Min(maxIndex, newPos + visibleLines * _bytesPerLine);
                break;
            case Key.Tab:
                SetActivePane(_activePane == HexViewPane.Hex ? HexViewPane.Ascii : HexViewPane.Hex);
                e.Handled = true;
                return;
            case Key.Delete:
            case Key.Back:
                if (!IsReadOnly) HandleDelete(e.Key, dataLength);
                e.Handled = true;
                return;
            default:
                return;
        }

        _editingHighNibble = false;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            UpdateSelection(SelectionAnchor, newPos);
        }
        else
        {
            CursorPosition = newPos;
            SelectionStart = newPos;
            SelectionLength = newPos < maxIndex ? 1 : 0;
        }

        EnsureCursorVisible();
        e.Handled = true;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);

        if (_ignoreTextInput)
        {
            _ignoreTextInput = false;
            return;
        }

        var buffer = Buffer;
        if (IsReadOnly || buffer is null || e.Text is not { } text) return;

        foreach (var c in text)
        {
            if (_activePane == HexViewPane.Ascii)
            {
                if (c is >= ' ' and <= '~')
                {
                    HandleAsciiInput((byte)c);
                    e.Handled = true;
                }
            }
            else if (ParseHexDigit(c) is { } nibble)
            {
                HandleHexInput(nibble, buffer.Length);
                e.Handled = true;
            }
        }
    }

    // Windows reports AltGr as Control+Alt, so that combination still types characters there
    private bool IsShortcutModifier(KeyModifiers modifiers) => UsesMacKeys
        ? (modifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0
        : modifiers.HasFlag(KeyModifiers.Meta) || (modifiers & (KeyModifiers.Control | KeyModifiers.Alt)) == KeyModifiers.Control;

    private void HandleAsciiInput(byte value)
    {
        var buffer = Buffer;
        if (buffer is null) return;

        var pos = CursorPosition;
        var isInsert = IsInsertMode && pos < buffer.Length;
        var newPos = pos + 1;
        RaiseEvent(new ByteModifiedEventArgs(ByteModifiedEvent, this, pos, value, newPos, isInsert, ByteInputPart.Whole));
        _editingHighNibble = false;

        CursorPosition = newPos;
        SelectionStart = newPos;
        SelectionLength = newPos < (Buffer?.Length ?? 0) ? 1 : 0;
        EnsureCursorVisible();
    }

    private void SetActivePane(HexViewPane pane)
    {
        if (_activePane == pane) return;

        _activePane = pane;
        _editingHighNibble = false;
        EnsureCursorVisible();
        InvalidateVisual();
    }

    private void HandleHexInput(int nibble, long maxIndex)
    {
        var buffer = Buffer;
        if (buffer is null) return;

        var pos = CursorPosition;
        var dataLength = buffer.Length;

        if (pos == dataLength || !_editingHighNibble)
        {
            var isInsert = IsInsertMode && pos < dataLength;
            var highValue = pos == dataLength || isInsert
                ? (byte)(nibble << 4)
                : (byte)((nibble << 4) | (buffer.ReadByte(pos) & 0x0F));
            RaiseEvent(new ByteModifiedEventArgs(ByteModifiedEvent, this, pos, highValue, pos, isInsert, ByteInputPart.HighNibble));
            _editingHighNibble = true;
            _highNibbleInserted = isInsert || pos == dataLength;
            SelectionStart = pos;
            SelectionLength = 1;
            EnsureCursorVisible();
            return;
        }

        var lowValue = (byte)((buffer.ReadByte(pos) & 0xF0) | nibble);
        var newPos = Math.Min(maxIndex, pos + 1);
        RaiseEvent(new ByteModifiedEventArgs(ByteModifiedEvent, this, pos, lowValue, newPos, false, ByteInputPart.LowNibble));
        _editingHighNibble = false;

        CursorPosition = newPos;
        SelectionStart = newPos;
        SelectionLength = newPos < maxIndex ? 1 : 0;
        EnsureCursorVisible();
    }

    private void HandleDelete(Key key, long dataLength)
    {
        var range = key == Key.Back && _editingHighNibble && _highNibbleInserted && SelectionLength < 2
            ? (CursorPosition, 1L)
            : GetDeleteRange(key, SelectionStart, SelectionLength, CursorPosition, dataLength);
        if (range is null) return;

        var (deleteIndex, deleteCount) = range.Value;
        var newPos = Math.Clamp(deleteIndex, 0, dataLength - deleteCount);

        RaiseEvent(new BytesDeletedEventArgs(BytesDeletedEvent, this, deleteIndex, deleteCount, newPos));

        _editingHighNibble = false;
        CursorPosition = newPos;
        SelectionStart = newPos;
        SelectionLength = newPos < dataLength - deleteCount ? 1 : 0;
        EnsureCursorVisible();
    }

    internal static (long Index, long Count)? GetDeleteRange(
        Key key, long selectionStart, long selectionLength, long cursorPosition, long dataLength)
    {
        long deleteIndex;
        long deleteCount;

        if (selectionLength >= 2)
        {
            deleteIndex = selectionStart;
            // The selection may include the virtual cell just past EOF, so clamp it to the data length
            deleteCount = Math.Min(selectionLength, dataLength - selectionStart);
        }
        else if (key == Key.Delete)
        {
            if (cursorPosition >= dataLength) return null;
            deleteIndex = cursorPosition;
            deleteCount = 1;
        }
        else if (key == Key.Back)
        {
            if (cursorPosition <= 0) return null;
            deleteIndex = cursorPosition - 1;
            deleteCount = 1;
        }
        else
        {
            return null;
        }

        return deleteCount <= 0 ? null : (deleteIndex, deleteCount);
    }

    internal static int? ParseHexDigit(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => c - 'a' + 0xA,
        >= 'A' and <= 'F' => c - 'A' + 0xA,
        _ => null,
    };
}
