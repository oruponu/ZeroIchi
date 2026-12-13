using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.Commands;
using ZeroIchi.Models.IO;
using ZeroIchi.Models.PieceTables;

namespace ZeroIchi.Models;

public sealed class BinaryDocument : IDisposable
{
    private readonly record struct WritePlanEntry(Piece Piece, long OutputOffset);
    private readonly record struct OverwrittenRange(long Offset, byte[] Bytes);
    private readonly record struct HistorySavePlan(IEditCommand? DiscardThrough, Dictionary<IEditCommand, byte[]> RetainedBytes);
    private readonly record struct SavePlan(HistorySavePlan History, WritePlanEntry[] Entries, long FinalSize, bool NeedsShift);

    private const int ReplaceAttempts = 4;
    private const int TempFileAttempts = 8;
    private const int WriteChunkSize = 81920;
    private static readonly TimeSpan ReplaceRetryDelay = TimeSpan.FromMilliseconds(50);

    private ByteBuffer _original;
    private PieceTable _pieceTable;
    private PieceTableByteBuffer _buffer;
    private readonly UndoRedoManager _undoRedoManager = new();
    private readonly Lock _snapshotLock = new();
    private readonly List<ByteBuffer> _deferredReleases = [];
    private int _liveSnapshotCount;
    private long[]? _leftFileLengths;

    public event EventHandler? Changed;

    public string FilePath { get; private set; }
    public string FileName { get; private set; }
    public ByteBuffer Buffer => _buffer;
    public long FileSize => _pieceTable.Length;
    public bool IsModified =>
        _pieceTable.Length != _original.Length || _pieceTable.HasAddPieces || _leftFileLengths is not null;
    public bool IsNew => FilePath == "";
    public bool IsSaving { get; private set; }
    public bool IsUsable => _original is not MappedByteBuffer { IsReadable: false };
    public bool CanUndo => _undoRedoManager.CanUndo;
    public bool CanRedo => _undoRedoManager.CanRedo;
    internal ByteBuffer Original => _original;
    internal Func<Stream, Stream>? InPlaceStreamWrapper { get; set; }
    internal Func<ByteBuffer, ByteBuffer>? SaveSourceWrapper { get; set; }
    internal Action? ReplaceRetrying { get; set; }
    internal Func<string, FileId> FileIdProvider { get; set; } = FileIdentity.Get;
    internal Func<string, string> TempPathFactory { get; set; } = TempFileName.Create;
    internal Action<string, string> MetadataCopier { get; set; } = FileMetadata.Copy;
    internal long UndoRetentionLimit { get; set; } = 64L * 1024 * 1024;
    internal PieceTable CurrentPieceTable => _pieceTable;
    internal int LiveSnapshotCount
    {
        get
        {
            lock (_snapshotLock)
                return _liveSnapshotCount;
        }
    }

    private BinaryDocument(string filePath, ByteBuffer original)
    {
        FilePath = filePath;
        FileName = filePath == "" ? "Untitled" : Path.GetFileName(filePath);
        _original = original;
        _pieceTable = new PieceTable(original);
        _buffer = new PieceTableByteBuffer(_pieceTable);
    }

    public static BinaryDocument CreateNew() => new("", new ArrayByteBuffer([]));

    public static BinaryDocument Open(string path)
    {
        if (File.Exists(path))
            path = File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path;

        return new BinaryDocument(path, new MappedByteBuffer(path));
    }

    public PieceTableEdit WriteByte(long index, byte value)
    {
        ThrowIfSaving();
        return _pieceTable.WriteByte(index, value);
    }

    public PieceTableEdit AppendByte(byte value)
    {
        ThrowIfSaving();
        return _pieceTable.AppendByte(value);
    }

    public PieceTableEdit InsertBytes(long index, byte[] bytes)
    {
        ThrowIfSaving();
        return _pieceTable.InsertBytes(index, bytes);
    }

    public PieceTableEdit ReplaceBytes(long index, long count, byte[] bytes)
    {
        ThrowIfSaving();
        return _pieceTable.ReplaceBytes(index, count, bytes);
    }

    public PieceTableEdit DeleteBytes(long index, long count)
    {
        ThrowIfSaving();
        return _pieceTable.DeleteBytes(index, count);
    }

    public void UndoEdit(PieceTableEdit edit)
    {
        ThrowIfSaving();
        _pieceTable.UndoEdit(edit);
    }

    public void RedoEdit(PieceTableEdit edit)
    {
        ThrowIfSaving();
        _pieceTable.RedoEdit(edit);
    }

    internal byte[] ReadPieces(IReadOnlyList<Piece> pieces) => _pieceTable.ReadPieces(pieces);

    public void ExecuteCommand(IEditCommand command)
    {
        ThrowIfSaving();
        if (!ReferenceEquals(command.Document, this))
            throw new InvalidOperationException();

        _undoRedoManager.ExecuteCommand(command);
        OnChanged();
    }

    public void ReplaceLastCommand(IEditCommand expected, IEditCommand replacement)
    {
        ThrowIfSaving();
        if (!ReferenceEquals(expected.Document, this) || !ReferenceEquals(replacement.Document, this))
            throw new InvalidOperationException();

        _undoRedoManager.ReplaceLast(expected, replacement);
        OnChanged();
    }

    public IEditCommand? Undo()
    {
        ThrowIfSaving();
        return RaiseChangedIfApplied(_undoRedoManager.Undo());
    }

    public IEditCommand? Redo()
    {
        ThrowIfSaving();
        return RaiseChangedIfApplied(_undoRedoManager.Redo());
    }

    private IEditCommand? RaiseChangedIfApplied(IEditCommand? command)
    {
        if (command is not null)
            OnChanged();
        return command;
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private void ThrowIfSaving()
    {
        if (IsSaving)
            throw new InvalidOperationException("The document is being saved.");
    }

    // Snapshots borrow the original, so saving rejects live snapshots and disposing defers the release
    private void ThrowIfSnapshotsAlive()
    {
        if (LiveSnapshotCount > 0)
            throw new InvalidOperationException("Snapshots of the document are still alive.");
    }

    public bool IsByteModified(long index) => _pieceTable.IsModified(index);

    public ByteBuffer CreateSnapshot()
    {
        ThrowIfSaving();
        lock (_snapshotLock)
            _liveSnapshotCount++;
        return _pieceTable.CreateSnapshot(released: ReleaseSnapshot);
    }

    // Suits scans over the whole document; many small reads are faster through CreateSnapshot
    public ByteBuffer CreateSequentialSnapshot()
    {
        ThrowIfSaving();
        var file = OpenOriginalFile();
        lock (_snapshotLock)
            _liveSnapshotCount++;
        return file is null
            ? _pieceTable.CreateSnapshot(released: ReleaseSnapshot)
            : _pieceTable.CreateSnapshot(ownedOriginal: file, released: ReleaseSnapshot);
    }

    private void ReleaseSnapshot()
    {
        ByteBuffer[] releases;
        lock (_snapshotLock)
        {
            if (--_liveSnapshotCount > 0 || _deferredReleases.Count == 0) return;
            releases = [.. _deferredReleases];
            _deferredReleases.Clear();
        }

        foreach (var buffer in releases)
            buffer.Dispose();
    }

    public void Save()
    {
        ThrowIfSaving();
        ThrowIfSnapshotsAlive();
        if (!IsModified || IsNew) return;

        IsSaving = true;
        try
        {
            var plan = PlanSave();
            string? tempPath = null;
            if (plan.NeedsShift)
            {
                using var snapshot = CreateSaveSnapshot();
                tempPath = WriteTempFile(FilePath, WrapSaveSource(snapshot), progress: null);
            }

            var historyLost = new StrongBox<bool>();
            try
            {
                WriteSavedFile(plan, tempPath, historyLost);
            }
            catch
            {
                DiscardHistoryIf(historyLost.Value);
                throw;
            }
            ReloadSavedOriginal(plan).Dispose();
        }
        finally
        {
            IsSaving = false;
        }

        OnChanged();
    }

    public async Task SaveAsync(IProgress<long>? progress = null)
    {
        ThrowIfSaving();
        ThrowIfSnapshotsAlive();
        if (!IsModified || IsNew) return;

        IsSaving = true;
        try
        {
            var plan = PlanSave();
            string? tempPath = null;
            if (plan.NeedsShift)
            {
                using var snapshot = CreateSaveSnapshot();
                var source = WrapSaveSource(snapshot);
                tempPath = await Task.Run(() => WriteTempFile(FilePath, source, progress));
            }

            var historyLost = new StrongBox<bool>();
            try
            {
                await Task.Run(() => WriteSavedFile(plan, tempPath, historyLost));
            }
            catch
            {
                DiscardHistoryIf(historyLost.Value);
                throw;
            }
            var previous = ReloadSavedOriginal(plan);
            await Task.Run(previous.Dispose);
        }
        finally
        {
            IsSaving = false;
        }

        OnChanged();
    }

    private SavePlan PlanSave()
    {
        var historyPlan = PlanHistoryForSave();
        var (entries, finalSize, needsShift) = ComputeWritePlan();
        return new SavePlan(historyPlan, entries, finalSize, needsShift);
    }

    // Unlocks the original while writing, but keeps it readable, so the caller may read the document meanwhile
    private void WriteSavedFile(SavePlan plan, string? tempPath, StrongBox<bool> historyLost)
    {
        if (plan.NeedsShift)
            ReplaceOriginalFile(tempPath!);
        else
            SaveInPlace(plan.Entries, plan.FinalSize, historyLost);
    }

    private void DiscardHistoryIf(bool historyLost)
    {
        if (!historyLost) return;

        _undoRedoManager.Clear();
        if (IsUsable)
            OnChanged();
    }

    // The unlocked original no longer matches the file, so it must not stay usable if the file cannot be mapped again
    private ByteBuffer ReloadSavedOriginal(SavePlan plan)
    {
        try
        {
            return ReloadOriginal(FilePath, plan.History);
        }
        catch
        {
            (_original as MappedByteBuffer)?.ReleaseMapping();
            throw;
        }
    }

    private ByteBuffer ReloadOriginal(string path, HistorySavePlan historyPlan)
    {
        var newOriginal = new MappedByteBuffer(path);
        var previous = _original;
        ResetPieceTable(newOriginal);
        _leftFileLengths = null;
        CommitHistoryAfterSave(historyPlan);
        return previous;
    }

    private void SaveInPlace(WritePlanEntry[] entries, long finalSize, StrongBox<bool> historyLost)
    {
        var originalLength = _original.Length;
        var overwrittenRanges = ReadOverwrittenRanges(entries);
        var workBuffer = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            try
            {
                (_original as MappedByteBuffer)?.UnlockForWrite();
                using var fs = new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, MappedByteBuffer.WriterShare, bufferSize: 0);
                var startLength = fs.Length;
                if (!IsAcceptedFileLength(startLength)) throw FileResizedExternally();
                var stream = InPlaceStreamWrapper?.Invoke(fs) ?? fs;
                try
                {
                    WritePiecesInPlace(stream, entries, finalSize, workBuffer, _pieceTable.ReadAddBuffer);
                    fs.Flush(flushToDisk: true);
                }
                catch
                {
                    var restored = TryRestoreOverwrittenRanges(stream, fs, overwrittenRanges, originalLength);
                    historyLost.Value = !restored;
                    _leftFileLengths = restored
                        ? null
                        : TryGetLength(stream) is { } leftLength
                            ? [leftLength]
                            : [originalLength, startLength, finalSize];
                    throw;
                }
            }
            catch
            {
                (_original as MappedByteBuffer)?.RestoreMapping();
                throw;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(workBuffer);
        }
    }

    private List<OverwrittenRange> ReadOverwrittenRanges(WritePlanEntry[] entries)
    {
        var ranges = new List<OverwrittenRange>();
        foreach (var entry in entries)
        {
            if (entry.Piece.Source != PieceSource.Add || entry.OutputOffset >= _original.Length) continue;

            var length = (int)Math.Min(entry.Piece.Length, _original.Length - entry.OutputOffset);
            ranges.Add(new OverwrittenRange(entry.OutputOffset, _original.SliceToArray(entry.OutputOffset, length)));
        }
        return ranges;
    }

    private static bool TryRestoreOverwrittenRanges(
        Stream stream, FileStream file, List<OverwrittenRange> ranges, long originalLength)
    {
        var restored = true;
        foreach (var range in ranges)
        {
            try
            {
                stream.Position = range.Offset;
                stream.Write(range.Bytes);
            }
            catch
            {
                restored = false;
            }
        }

        try
        {
            stream.SetLength(originalLength);
        }
        catch
        {
            restored = false;
        }

        try
        {
            file.Flush(flushToDisk: true);
        }
        catch
        {
            restored = false;
        }

        return restored;
    }

    private static long? TryGetLength(Stream stream)
    {
        try
        {
            return stream.Length;
        }
        catch
        {
            return null;
        }
    }

    private bool IsAcceptedFileLength(long length) =>
        _leftFileLengths is null ? length == _original.Length : _leftFileLengths.Contains(length);

    private void ReplaceOriginalFile(string tempPath)
    {
        try
        {
            (_original as MappedByteBuffer)?.UnlockForWrite();
            MetadataCopier(FilePath, tempPath);
            ReplaceFile(tempPath, FilePath);
        }
        catch
        {
            if (!File.Exists(FilePath))
            {
                File.Move(tempPath, FilePath);
            }
            else
            {
                (_original as MappedByteBuffer)?.RestoreMapping();
                TryDeleteTempFile(tempPath);
                throw;
            }
        }
    }

    // Antivirus and sync software may briefly open a file that was just written, so retry while the destination is intact
    private void ReplaceFile(string source, string destination)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Replace(source, destination, destinationBackupFileName: null);
                return;
            }
            catch (IOException) when (attempt < ReplaceAttempts && File.Exists(source) && File.Exists(destination))
            {
                ReplaceRetrying?.Invoke();
                Thread.Sleep(ReplaceRetryDelay * attempt);
            }
        }
    }

    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            File.Delete(tempPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private ByteBuffer CreateSaveSnapshot() =>
        OpenOriginalFile() is { } file
            ? _pieceTable.CreateSnapshot(ownedOriginal: file)
            : _pieceTable.CreateSnapshot();

    // Reading the whole original through the mapping would make releasing the mapping slow, so read it from a separate handle
    private FileByteBuffer? OpenOriginalFile()
    {
        if (_original is not MappedByteBuffer { IsMapped: true })
            return null;

        var file = new FileByteBuffer(FilePath);
        if (!IsAcceptedFileLength(file.Length))
        {
            file.Dispose();
            throw FileResizedExternally();
        }
        return file;
    }

    // On Unix another program can resize the file while the document has it open
    private static IOException FileResizedExternally() =>
        new("The file was resized by another program.");

    private ByteBuffer WrapSaveSource(ByteBuffer snapshot) => SaveSourceWrapper?.Invoke(snapshot) ?? snapshot;

    private string WriteTempFile(string destinationPath, ByteBuffer source, IProgress<long>? progress)
    {
        var fs = CreateTempFile(destinationPath, out var tempPath);
        var buffer = ArrayPool<byte>.Shared.Rent(WriteChunkSize);
        try
        {
            using (fs)
            {
                long written = 0;
                while (written < source.Length)
                {
                    var chunk = (int)Math.Min(source.Length - written, WriteChunkSize);
                    source.ReadBytes(written, buffer, 0, chunk);
                    fs.Write(buffer, 0, chunk);
                    written += chunk;
                    progress?.Report(written);
                }
                fs.Flush(flushToDisk: true);
            }
            return tempPath;
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    // Only ever creates a new file, so a file that another program or another save owns is never overwritten
    private FileStream CreateTempFile(string destinationPath, out string tempPath)
    {
        for (var attempt = 1; ; attempt++)
        {
            tempPath = TempPathFactory(destinationPath);
            try
            {
                return new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (IOException) when (attempt < TempFileAttempts && Path.Exists(tempPath))
            {
            }
        }
    }

    public async Task SaveAsAsync(string path, IProgress<long>? progress = null)
    {
        ThrowIfSaving();
        ThrowIfSnapshotsAlive();
        if (File.Exists(path))
            path = File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path;

        if (!IsNew && File.Exists(path) && IsCurrentFile(path))
        {
            await SaveAsync(progress);
            return;
        }

        IsSaving = true;
        try
        {
            var historyPlan = PlanHistoryForSave();
            string tempPath;
            using (var snapshot = CreateSaveSnapshot())
            {
                var source = WrapSaveSource(snapshot);
                tempPath = await Task.Run(() => WriteTempFile(path, source, progress));
            }

            await Task.Run(() => MoveSavedFile(tempPath, path));

            var previous = ReloadOriginal(path, historyPlan);
            await Task.Run(previous.Dispose);

            FilePath = path;
            FileName = Path.GetFileName(path);
        }
        finally
        {
            IsSaving = false;
        }

        OnChanged();
    }

    private void MoveSavedFile(string tempPath, string path)
    {
        try
        {
            if (File.Exists(path))
            {
                MetadataCopier(path, tempPath);
                ReplaceFile(tempPath, path);
            }
            else
                File.Move(tempPath, path);
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    private bool IsCurrentFile(string path)
    {
        try
        {
            return FileIdProvider(path) == FileIdProvider(FilePath);
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    private HistorySavePlan PlanHistoryForSave()
    {
        var retainedBytes = new Dictionary<IEditCommand, byte[]>();
        long total = 0;
        foreach (var command in _undoRedoManager.UndoCommandsNewestFirst)
        {
            total += command.RetainedLength;
            if (total > UndoRetentionLimit)
                return new HistorySavePlan(command, retainedBytes);

            if (command.CaptureRetainedBytes() is { } bytes)
                retainedBytes.Add(command, bytes);
        }
        return new HistorySavePlan(null, retainedBytes);
    }

    private void CommitHistoryAfterSave(HistorySavePlan plan)
    {
        if (plan.DiscardThrough is not null)
            _undoRedoManager.DiscardUndoThrough(plan.DiscardThrough);

        foreach (var command in _undoRedoManager.AllCommands)
            command.CommitSave(plan.RetainedBytes.GetValueOrDefault(command));
    }

    public void Dispose()
    {
        bool deferred;
        lock (_snapshotLock)
        {
            deferred = _liveSnapshotCount > 0;
            if (deferred) _deferredReleases.Add(_original);
        }

        if (!deferred) _original.Dispose();
        _undoRedoManager.Clear();
        ResetPieceTable(new ArrayByteBuffer([]));
    }

    private void ResetPieceTable(ByteBuffer newOriginal)
    {
        var newTable = new PieceTable(newOriginal);
        var newBuffer = new PieceTableByteBuffer(newTable);

        _original = newOriginal;
        _pieceTable = newTable;
        _buffer = newBuffer;
    }

    private (WritePlanEntry[] Entries, long FinalSize, bool NeedsShift) ComputeWritePlan()
    {
        var pieces = _pieceTable.Pieces;
        var entries = new WritePlanEntry[pieces.Count];
        long outputOffset = 0;
        var needsShift = false;

        for (var i = 0; i < pieces.Count; i++)
        {
            var piece = pieces[i];
            entries[i] = new WritePlanEntry(piece, outputOffset);
            if (piece.Source == PieceSource.Original && outputOffset != piece.Offset)
                needsShift = true;
            outputOffset += piece.Length;
        }

        // Truncated bytes are not backed up, so a failed in-place save could not restore them
        if (outputOffset < _original.Length)
            needsShift = true;

        return (entries, outputOffset, needsShift);
    }

    private static void WritePiecesInPlace(
        Stream stream, WritePlanEntry[] entries, long finalSize, byte[] workBuffer,
        Action<long, byte[], int, int> readAddBuffer)
    {
        if (finalSize != stream.Length)
            stream.SetLength(finalSize);

        foreach (var entry in entries)
        {
            if (entry.Piece.Source != PieceSource.Add) continue;

            stream.Position = entry.OutputOffset;
            var remaining = entry.Piece.Length;
            var srcOffset = entry.Piece.Offset;
            while (remaining > 0)
            {
                var chunk = (int)Math.Min(remaining, workBuffer.Length);
                readAddBuffer(srcOffset, workBuffer, 0, chunk);
                stream.Write(workBuffer, 0, chunk);
                srcOffset += chunk;
                remaining -= chunk;
            }
        }
    }

}
