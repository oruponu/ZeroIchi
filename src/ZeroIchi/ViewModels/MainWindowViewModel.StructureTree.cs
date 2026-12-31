using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ZeroIchi.Models;
using ZeroIchi.Models.FileStructure;
using ZeroIchi.Models.FileStructure.Ksy;

namespace ZeroIchi.ViewModels;

public partial class MainWindowViewModel
{
    private CancellationTokenSource? _structureCts;
    private Task _parseTail = Task.CompletedTask;
    private int _structurePauseCount;
    private bool _structureUpdatePending;
    private HashSet<string> _expandedHint = [];
    private bool _isFirstTreePending = true;
    private int _busySequence;
    private int _busyOwner;
    private bool _isSyncingSelection;
    private bool _isStructureItemPicked;

    internal KsyFormatRegistry KsyFormats { get; set; } = KsyFormatRegistry.Default;

    internal TimeSpan StructureDebounce { get; set; } = TimeSpan.FromMilliseconds(250);

    internal TimeSpan StructureBusyDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    internal Task StructureUpdate { get; private set; } = Task.CompletedTask;

    public ObservableCollection<StructureTreeItem> StructureTreeItems { get; } = [];

    [ObservableProperty]
    public partial StructureColorMap? StructureColors { get; set; }

    [ObservableProperty]
    public partial bool IsStructureParsing { get; set; }

    [ObservableProperty]
    public partial StructureTreeItem? SelectedStructureItem { get; set; }

    [ObservableProperty]
    public partial bool IsInspectorBigEndian { get; set; }

    public ObservableCollection<InspectorRow> InspectorRows { get; } = [];

    partial void OnSelectedStructureItemChanged(StructureTreeItem? value)
    {
        if (_isSyncingSelection || value is null) return;
        SelectStructureItemRange(value);
    }

    public void SelectStructureItemRange(StructureTreeItem item)
    {
        _isStructureItemPicked = true;
        if (Document?.Buffer is not { } buffer || !item.Node.HasRange) return;
        var length = buffer.Length;
        var offset = Math.Min(item.Node.Offset, length);
        _isSyncingSelection = true;
        try
        {
            CursorPosition = offset;
            SelectionStart = offset;
            SelectionLength = Math.Min(item.Node.Length, length - offset);
        }
        finally
        {
            _isSyncingSelection = false;
        }
    }

    private void SyncStructureTreeSelection(long cursorPosition)
    {
        _isStructureItemPicked = false;
        StructureTreeItem? best = null;
        foreach (var item in StructureTreeItems)
        {
            var offset = item.Node.Offset;
            if (offset <= cursorPosition && cursorPosition < offset + item.Node.Length)
            {
                if (best is null || item.Depth >= best.Depth)
                    best = item;
            }
        }

        if (best != SelectedStructureItem)
        {
            _isSyncingSelection = true;
            try
            {
                SelectedStructureItem = best;
            }
            finally
            {
                _isSyncingSelection = false;
            }
        }
    }

    partial void OnIsInspectorVisibleChanged(bool value)
    {
        if (value) UpdateInspector();
    }

    partial void OnIsInspectorBigEndianChanged(bool value) => UpdateInspector();

    private void ScheduleStructureUpdate(bool immediate)
    {
        _structureCts?.Cancel();
        _structureCts = null;

        if (Document is not { Buffer.Length: > 0 } document)
        {
            ClearAnalysis();
            StructureUpdate = Task.CompletedTask;
            return;
        }

        if (_structurePauseCount > 0)
        {
            _structureUpdatePending = true;
            return;
        }

        _structureCts = new CancellationTokenSource();
        StructureUpdate = UpdateStructureAsync(document, DataVersion, immediate, _structureCts.Token);
    }

    // Task.Run takes no token: cancelling before it starts would skip awaiting the previous parse
    private async Task UpdateStructureAsync(BinaryDocument document, int version, bool immediate,
        CancellationToken cancellationToken)
    {
        var busyId = 0;
        try
        {
            if (!immediate) await Task.Delay(StructureDebounce, cancellationToken);
            var snapshot = document.CreateSnapshot();
            var formats = KsyFormats;
            var previous = _parseTail;
            var parse = Task.Run(async () =>
            {
                try
                {
                    await previous;
                    cancellationToken.ThrowIfCancellationRequested();
                    return DocumentAnalysis.Analyze(formats, snapshot, cancellationToken);
                }
                finally
                {
                    snapshot.Dispose();
                }
            });
            _parseTail = parse.ContinueWith(static _ => { }, TaskScheduler.Default);
            if (await Task.WhenAny(parse, Task.Delay(StructureBusyDelay, cancellationToken)) != parse
                && !parse.IsCompleted && !cancellationToken.IsCancellationRequested)
            {
                busyId = ++_busySequence;
                _busyOwner = busyId;
                IsStructureParsing = true;
            }
            var analysis = await parse;
            if (cancellationToken.IsCancellationRequested || Document != document || DataVersion != version) return;
            ApplyAnalysis(analysis);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (!cancellationToken.IsCancellationRequested && Document == document && DataVersion == version)
                ApplyAnalysis(null);
        }
        finally
        {
            if (busyId != 0 && _busyOwner == busyId) IsStructureParsing = false;
        }
    }

    private void ApplyAnalysis(DocumentAnalysis? analysis)
    {
        StatusBarFileTypeText = analysis?.FileType.Extension ?? "";
        var expanded = StructureTreeItems.Count > 0 ? CollectExpanded() : _expandedHint;
        ClearStructureItems();

        if (analysis?.Structure is not { } structure)
        {
            _expandedHint = expanded;
            StructureColors = null;
            return;
        }

        if (_isFirstTreePending)
        {
            _isFirstTreePending = false;
            expanded = StructureTreeRows.InitialExpansion(structure.Root);
        }
        StructureColors = structure.Colors;
        AddTreeItems(StructureTreeRows.Children(structure.Root, ""), 0, expanded);
        CollapseStructureTreeCommand.NotifyCanExecuteChanged();
        SyncStructureTreeSelection(CursorPosition);
    }

    private void ClearAnalysis()
    {
        if (StructureTreeItems.Count > 0) _expandedHint = CollectExpanded();
        ClearStructureItems();
        StructureColors = null;
        StatusBarFileTypeText = "";
    }

    // Clearing the items does not update ListBox.SelectedValue, which would keep the old tree alive
    private void ClearStructureItems()
    {
        SelectedStructureItem = null;
        StructureTreeItems.Clear();
        CollapseStructureTreeCommand.NotifyCanExecuteChanged();
    }

    private void RefreshStructureTreeText()
    {
        foreach (var item in StructureTreeItems)
            item.RefreshText();
    }

    private HashSet<string> CollectExpanded()
    {
        var expanded = new HashSet<string>();
        foreach (var item in StructureTreeItems)
        {
            if (item.HasChildren && item.IsExpanded)
                expanded.Add(item.Key);
            // Opens the list if the next parse can no longer omit it
            if (item.OmittedListKey is { } list)
                expanded.Add(list);
        }
        return expanded;
    }

    internal async Task PauseStructureUpdatesAsync()
    {
        _structurePauseCount++;
        if (!StructureUpdate.IsCompleted) _structureUpdatePending = true;
        _structureCts?.Cancel();
        _structureCts = null;
        await _parseTail;
    }

    internal void ResumeStructureUpdates()
    {
        _structurePauseCount--;
        if (_structurePauseCount > 0 || !_structureUpdatePending) return;

        _structureUpdatePending = false;
        ScheduleStructureUpdate(immediate: true);
    }

    private void AddTreeItems(List<StructureTreeRow> rows, int depth, HashSet<string> expanded)
    {
        foreach (var row in rows)
        {
            var item = CreateTreeItem(row, depth, expanded.Contains(row.Key));
            StructureTreeItems.Add(item);
            if (item.IsExpanded)
                AddTreeItems(StructureTreeRows.Children(row.Node, row.Key), depth + 1, expanded);
        }
    }

    private StructureTreeItem CreateTreeItem(StructureTreeRow row, int depth, bool isExpanded) =>
        new(row.Node, depth, isExpanded)
        {
            Key = row.Key,
            OmittedListKey = row.OmittedListKey,
            ToggleExpandCommand = ToggleExpandCommand,
        };

    [RelayCommand]
    private void ToggleExpand(StructureTreeItem item)
    {
        var index = StructureTreeItems.IndexOf(item);
        if (index < 0) return;

        if (item.IsExpanded)
        {
            item.IsExpanded = false;
            var removeStart = index + 1;
            while (removeStart < StructureTreeItems.Count
                   && StructureTreeItems[removeStart].Depth > item.Depth)
            {
                StructureTreeItems.RemoveAt(removeStart);
            }
        }
        else
        {
            item.IsExpanded = true;
            var insertIndex = index + 1;
            foreach (var row in StructureTreeRows.Children(item.Node, item.Key))
                StructureTreeItems.Insert(insertIndex++, CreateTreeItem(row, item.Depth + 1, isExpanded: false));
        }

        CollapseStructureTreeCommand.NotifyCanExecuteChanged();
        ReselectStructureItem();
    }

    private bool CanCollapseStructureTree => StructureTreeItems.Any(i => i is { HasChildren: true, IsExpanded: true });

    // Removing the rows one by one would be slow when there are many
    [RelayCommand(CanExecute = nameof(CanCollapseStructureTree))]
    private void CollapseStructureTree()
    {
        var selected = SelectedStructureItem;
        List<StructureTreeItem> top = [.. StructureTreeItems.Where(i => i.Depth == 0)];
        _isSyncingSelection = true;
        try
        {
            ClearStructureItems();
            foreach (var item in top)
            {
                item.IsExpanded = false;
                StructureTreeItems.Add(item);
            }
            if (selected is { Depth: 0 }) SelectedStructureItem = selected;
        }
        finally
        {
            _isSyncingSelection = false;
        }
        ReselectStructureItem();
    }

    // A picked node keeps the selection, which would otherwise move to a child at the same offset
    private void ReselectStructureItem()
    {
        if (!_isStructureItemPicked || SelectedStructureItem is not { } selected || !StructureTreeItems.Contains(selected))
            SyncStructureTreeSelection(CursorPosition);
    }

    // Rows are updated in place because replacing them makes the view rebuild and re-measure every row on each cursor move
    private void UpdateInspector()
    {
        List<DataInspectorEntry> entries = IsInspectorVisible && Document?.Buffer is { } buffer
            ? DataInspector.Inspect(buffer, CursorPosition, IsInspectorBigEndian)
            : [];

        for (var i = 0; i < entries.Count; i++)
        {
            var (label, value) = entries[i];
            if (i >= InspectorRows.Count)
                InspectorRows.Add(new InspectorRow(label, value));
            else if (InspectorRows[i].Label == label)
                InspectorRows[i].Value = value;
            else
                InspectorRows[i] = new InspectorRow(label, value);
        }

        while (InspectorRows.Count > entries.Count)
            InspectorRows.RemoveAt(InspectorRows.Count - 1);
    }
}
