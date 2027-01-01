using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Models.Commands;

namespace ZeroIchi.ViewModels;

public partial class MainWindowViewModel
{
    private IEditCommand? _pendingNibbleCommand;
    private Task _lastInspectorCopy = Task.CompletedTask;
    private CancellationTokenSource? _clipboardStatusCts;

    internal TimeSpan ClipboardStatusDuration { get; set; } = TimeSpan.FromSeconds(2);

    [ObservableProperty]
    public partial bool CanUndo { get; set; }

    [ObservableProperty]
    public partial bool CanRedo { get; set; }

    [ObservableProperty]
    public partial bool IsInsertMode { get; set; }

    [ObservableProperty]
    public partial string ClipboardStatusText { get; private set; } = "";

    public void OnByteModified(long index, byte value, long cursorPositionAfter,
        bool isInsert = false, ByteInputPart part = ByteInputPart.Whole)
    {
        if (Document is null || IsBusy) return;

        if (part == ByteInputPart.LowNibble && _pendingNibbleCommand is { } pending
            && ReferenceEquals(pending.Document, Document))
        {
            // Rebuild the same kind of command as the high nibble so an append stays an append after the undo
            IEditCommand replacement = pending switch
            {
                AppendByteCommand => new AppendByteCommand(Document, value, pending.CursorPositionBefore, cursorPositionAfter),
                InsertBytesCommand => new InsertBytesCommand(Document, index, [value], pending.CursorPositionBefore, cursorPositionAfter),
                _ => new WriteByteCommand(Document, index, value, pending.CursorPositionBefore, cursorPositionAfter),
            };
            _pendingNibbleCommand = null;
            Document.ReplaceLastCommand(pending, replacement);
            return;
        }

        IEditCommand command;
        if (index == Document.Buffer.Length)
        {
            command = new AppendByteCommand(Document, value, CursorPosition, cursorPositionAfter);
        }
        else if (isInsert && part != ByteInputPart.LowNibble)
        {
            command = new InsertBytesCommand(Document, index, [value], CursorPosition, cursorPositionAfter);
        }
        else
        {
            command = new WriteByteCommand(Document, index, value, CursorPosition, cursorPositionAfter);
        }

        Document.ExecuteCommand(command);
        _pendingNibbleCommand = part == ByteInputPart.HighNibble ? command : null;
    }

    private void EndPendingNibble() => _pendingNibbleCommand = null;

    [RelayCommand]
    private void ToggleInsertMode() => IsInsertMode = !IsInsertMode;

    public void OnBytesDeleted(long index, long count, long cursorPositionAfter)
    {
        if (Document is null || IsBusy) return;

        EndPendingNibble();
        var command = new DeleteBytesCommand(Document, index, count, CursorPosition, cursorPositionAfter);
        Document.ExecuteCommand(command);
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private void Undo()
    {
        if (Document is null) return;

        EndPendingNibble();
        var command = Document.Undo();
        if (command is null) return;

        CursorPosition = command.CursorPositionBefore;
        SelectByteAtCursor();
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private void Redo()
    {
        if (Document is null) return;

        EndPendingNibble();
        var command = Document.Redo();
        if (command is null) return;

        CursorPosition = command.CursorPositionAfter;
        SelectByteAtCursor();
    }

    private void SelectByteAtCursor()
    {
        SelectionStart = CursorPosition;
        SelectionLength = Document is { } document && CursorPosition < document.Buffer.Length ? 1 : 0;
    }

    private void UpdateUndoRedoState()
    {
        CanUndo = !IsBusy && (Document?.CanUndo ?? false);
        CanRedo = !IsBusy && (Document?.CanRedo ?? false);
    }

    internal static string? ToClipboardText(byte[] bytes, int maxBytes) =>
        bytes.Length <= maxBytes ? HexText.Format(bytes) : null;

    private bool CanCopy() =>
        Document is null || CopyRange.CanCopy(SelectionLength, SelectionStart, Document.Buffer.Length);

    private bool CanCut() => CanCopy() && !IsBusy;

    private byte[]? ReadSelectedBytes()
    {
        if (Document is null) return null;

        var length = CopyRange.EffectiveLength(SelectionLength, SelectionStart, Document.Buffer.Length);
        if (length <= 0) return null;

        var bytes = new byte[length];
        Document.Buffer.ReadBytes(SelectionStart, bytes, 0, (int)length);
        return bytes;
    }

    private static bool IsClipboardUnavailable(Exception ex) =>
        ex is ExternalException or TimeoutException or UnauthorizedAccessException or OperationCanceledException;

    private async Task<bool> TryWriteClipboardAsync(byte[] bytes)
    {
        try
        {
            await _clipboard.SetBytesAsync(bytes, ToClipboardText(bytes, ClipboardTextMaxBytes));
        }
        catch (Exception ex) when (IsClipboardUnavailable(ex))
        {
            ShowClipboardStatus(Strings.ClipboardCopyFailed);
            return false;
        }

        HideClipboardStatus();
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task CopyAsync()
    {
        if (ReadSelectedBytes() is { } bytes)
            await TryWriteClipboardAsync(bytes);
    }

    private static bool CanCopyInspectorValue(string? value) => value is not null;

    // All rows share this command and would otherwise be disabled during a copy
    [RelayCommand(CanExecute = nameof(CanCopyInspectorValue), AllowConcurrentExecutions = true)]
    private Task CopyInspectorValueAsync(string? value) => value is null
        ? Task.CompletedTask
        : _lastInspectorCopy = CopyInspectorValueAfterAsync(_lastInspectorCopy, value);

    private async Task CopyInspectorValueAfterAsync(Task previousCopy, string value)
    {
        // A write to a busy clipboard is retried and could otherwise finish after a later one
        await previousCopy;

        try
        {
            await _clipboard.SetTextAsync(value);
        }
        catch (Exception ex) when (IsClipboardUnavailable(ex))
        {
            ShowClipboardStatus(Strings.ClipboardCopyFailed);
            return;
        }

        ShowClipboardStatus(Strings.ClipboardCopied);
    }

    private async void ShowClipboardStatus(string text)
    {
        _clipboardStatusCts?.Cancel();
        var cts = _clipboardStatusCts = new CancellationTokenSource();
        ClipboardStatusText = text;

        try
        {
            await Task.Delay(ClipboardStatusDuration, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        ClipboardStatusText = "";
    }

    private void HideClipboardStatus()
    {
        _clipboardStatusCts?.Cancel();
        ClipboardStatusText = "";
    }

    [RelayCommand(CanExecute = nameof(CanCut))]
    private async Task CutAsync()
    {
        if (Document is not { } document || ReadSelectedBytes() is not { } bytes) return;

        var start = SelectionStart;
        var cursorPositionBefore = CursorPosition;
        var version = DataVersion;

        if (!await TryWriteClipboardAsync(bytes)) return;
        if (IsBusy || Document != document || DataVersion != version) return;

        EndPendingNibble();
        var command = new DeleteBytesCommand(document, start, bytes.Length, cursorPositionBefore, cursorPositionAfter: start);
        document.ExecuteCommand(command);

        CursorPosition = start;
        SelectByteAtCursor();
    }

    private async Task<byte[]?> TryReadClipboardAsync()
    {
        byte[]? bytes;
        try
        {
            bytes = await _clipboard.TryGetBytesAsync();
            if (bytes is null && await _clipboard.GetTextAsync() is { } text)
                bytes = HexText.Parse(text);
        }
        catch (Exception ex) when (IsClipboardUnavailable(ex))
        {
            ShowClipboardStatus(Strings.ClipboardPasteFailed);
            return null;
        }

        HideClipboardStatus();
        return bytes;
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task PasteAsync()
    {
        if (Document is not { } document) return;

        var cursorPositionBefore = CursorPosition;
        var version = DataVersion;
        var replaceCount = SelectionLength >= 2
            ? CopyRange.EffectiveLength(SelectionLength, SelectionStart, document.Buffer.Length)
            : 0;
        var insertIndex = replaceCount > 0 ? SelectionStart : CursorPosition;

        var bytes = await TryReadClipboardAsync();
        if (bytes is null || bytes.Length == 0 || IsBusy || Document != document || DataVersion != version) return;

        EndPendingNibble();
        var cursorPositionAfter = insertIndex + bytes.Length;
        EditCommand command = replaceCount > 0
            ? new ReplaceBytesCommand(document, insertIndex, replaceCount, bytes, cursorPositionBefore, cursorPositionAfter)
            : new InsertBytesCommand(document, insertIndex, bytes, cursorPositionBefore, cursorPositionAfter);
        document.ExecuteCommand(command);

        CursorPosition = cursorPositionAfter;
        SelectByteAtCursor();
    }

    [RelayCommand]
    private void SelectAll()
    {
        if (Document?.Buffer is not { Length: > 0 } buffer) return;

        SelectionStart = 0;
        SelectionLength = buffer.Length;
        CursorPosition = 0;
    }
}
