using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.Collections.Specialized;
using System.ComponentModel;
using ZeroIchi.Controls;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Views;

public sealed class SearchResultsSelection
{
    private readonly Control _pane;
    private readonly ListBox _list;
    private readonly HexViewControl _editor;
    private MainWindowViewModel? _viewModel;
    private SearchResultList? _results;
    private int _rowsInsertedAbove;
    private bool _scrollsToCurrentMatch;
    private bool _isSyncScheduled;
    private bool _isSyncing;

    public SearchResultsSelection(Control pane, ListBox list, HexViewControl editor)
    {
        _pane = pane;
        _list = list;
        _editor = editor;

        pane.DataContextChanged += (_, _) => Attach(pane.DataContext as MainWindowViewModel);
        pane.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.IsVisibleProperty) ScheduleSync(scrollsToCurrentMatch: true);
        };
        // The list also selects rows by itself, when a new search replaces its items
        list.SelectionChanged += (_, _) =>
        {
            if (!_isSyncing) ScheduleSync();
        };
        list.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (e.Pointer.Type != PointerType.Touch) GoToRow(e.Source);
        }, handledEventsToo: true);
        list.Tapped += (_, e) =>
        {
            if (e.Pointer.Type == PointerType.Touch) GoToRow(e.Source);
        };
        Attach(pane.DataContext as MainWindowViewModel);
    }

    // Layout rounds a row up to whole pixels, so at 125% a row takes 22.4
    private double RowHeight => LayoutHelper.RoundLayoutValueUp(22, LayoutHelper.GetLayoutScale(_list));

    private void GoToRow(object? source)
    {
        if ((source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { } row) return;

        _viewModel?.SelectSearchMatch(_list.IndexFromContainer(row));
        _editor.ScrollToCursorRow();
        _editor.Focus();
    }

    private void Attach(MainWindowViewModel? viewModel)
    {
        _viewModel?.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = viewModel;
        _viewModel?.PropertyChanged += OnViewModelPropertyChanged;
        AttachResults();
    }

    private void AttachResults()
    {
        _results?.CollectionChanged -= OnResultsChanged;
        _results = _viewModel?.SearchResults;
        _results?.CollectionChanged += OnResultsChanged;
        _rowsInsertedAbove = 0;
        ScheduleSync();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainWindowViewModel.SearchResults):
                AttachResults();
                break;
            case nameof(MainWindowViewModel.CurrentSearchMatchOffset):
                ScheduleSync(scrollsToCurrentMatch: true);
                break;
            case nameof(MainWindowViewModel.CurrentSearchMatchIndex):
                ScheduleSync();
                break;
        }
    }

    private void OnResultsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var firstVisibleRow = (_list.Scroll?.Offset.Y ?? 0) / RowHeight + _rowsInsertedAbove;
        if (e.NewStartingIndex <= firstVisibleRow) _rowsInsertedAbove += e.NewItems!.Count;
        ScheduleSync();
    }

    private void ScheduleSync(bool scrollsToCurrentMatch = false)
    {
        _scrollsToCurrentMatch |= scrollsToCurrentMatch;
        if (_isSyncScheduled) return;

        _isSyncScheduled = true;
        // At the default priority, a frame could show the rows out of place before the offset follows
        Dispatcher.UIThread.Post(Sync, DispatcherPriority.Normal);
    }

    private void Sync()
    {
        _isSyncScheduled = false;
        var index = _viewModel?.CurrentSearchMatchIndex ?? -1;
        _isSyncing = true;
        _list.SelectedIndex = index;
        _isSyncing = false;
        if (!_pane.IsVisible) return;

        // The offset cannot exceed the old height until the new rows are laid out
        _list.UpdateLayout();
        if (_rowsInsertedAbove > 0 && _list.Scroll is { } scroll)
            scroll.Offset += new Vector(0, _rowsInsertedAbove * RowHeight);
        _rowsInsertedAbove = 0;

        if (_scrollsToCurrentMatch && index >= 0) _list.ScrollIntoView(index);
        _scrollsToCurrentMatch = false;
    }
}
