using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
        ScheduleSync();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainWindowViewModel.CurrentSearchMatchOffset):
                ScheduleSync(scrollsToCurrentMatch: true);
                break;
            case nameof(MainWindowViewModel.SearchResults):
            case nameof(MainWindowViewModel.CurrentSearchMatchIndex):
                ScheduleSync();
                break;
        }
    }

    private void ScheduleSync(bool scrollsToCurrentMatch = false)
    {
        _scrollsToCurrentMatch |= scrollsToCurrentMatch;
        if (_isSyncScheduled) return;

        _isSyncScheduled = true;
        Dispatcher.UIThread.Post(Sync);
    }

    private void Sync()
    {
        _isSyncScheduled = false;
        var index = _viewModel?.CurrentSearchMatchIndex ?? -1;
        _isSyncing = true;
        _list.SelectedIndex = index;
        _isSyncing = false;
        if (!_pane.IsVisible) return;

        if (_scrollsToCurrentMatch && index >= 0) _list.ScrollIntoView(index);
        _scrollsToCurrentMatch = false;
    }
}
