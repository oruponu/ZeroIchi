using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using ZeroIchi.Controls;
using ZeroIchi.Models;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Views;

public sealed partial class MainWindow : Window, IShellWindow
{
    private const int RecentFileHeaderMaxPathLength = 50;

    private bool _isClosingConfirmed;
    private bool _isCloseInProgress;
    private MainWindowViewModel? _viewModel;
    private readonly List<MenuItem> _recentFileEntries = [];

    public string? StartupFilePath { get; set; }

    public MainWindow()
    {
        InitializeComponent();
        HexView.AddHandler(HexViewControl.ByteModifiedEvent, OnByteModified);
        HexView.AddHandler(HexViewControl.BytesDeletedEvent, OnBytesDeleted);
        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        SearchTextBox.KeyDown += OnSearchTextBoxKeyDown;
        GoToOffsetTextBox.KeyDown += OnGoToOffsetTextBoxKeyDown;
        SearchBar.PropertyChanged += OnOverlayBarPropertyChanged;
        GoToOffsetBar.PropertyChanged += OnOverlayBarPropertyChanged;
        StructureTreeList.Tapped += OnStructureTreeTapped;
        FileMenu.SubmenuOpened += OnFileMenuOpened;
        Opened += (_, _) => HexView.Focus();
        Opened += OnOpenedOpenStartupFile;

        // Registered here instead of XAML because window KeyBindings are evaluated before TextBox handles KeyDown.
        AddEditKeyBinding(Key.Z, KeyModifiers.Control, vm => vm.UndoCommand);
        AddEditKeyBinding(Key.Z, KeyModifiers.Control | KeyModifiers.Shift, vm => vm.RedoCommand);
        AddEditKeyBinding(Key.Y, KeyModifiers.Control, vm => vm.RedoCommand);
        AddEditKeyBinding(Key.C, KeyModifiers.Control, vm => vm.CopyCommand);
        AddEditKeyBinding(Key.X, KeyModifiers.Control, vm => vm.CutCommand);
        AddEditKeyBinding(Key.V, KeyModifiers.Control, vm => vm.PasteCommand);
        AddEditKeyBinding(Key.A, KeyModifiers.Control, vm => vm.SelectAllCommand);
        AddEditKeyBinding(Key.Insert, KeyModifiers.None, vm => vm.ToggleInsertModeCommand);
    }

    private void AddEditKeyBinding(Key key, KeyModifiers modifiers, Func<MainWindowViewModel, ICommand> selectCommand)
    {
        KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(key, modifiers),
            Command = new TextInputAwareCommand(
                () => DataContext is MainWindowViewModel vm ? selectCommand(vm) : null,
                () => FocusManager?.GetFocusedElement()),
        });
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        _viewModel?.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel?.SearchFocusRequested -= OnSearchFocusRequested;
        _viewModel?.GoToOffsetFocusRequested -= OnGoToOffsetFocusRequested;
        _viewModel = DataContext as MainWindowViewModel;
        _viewModel?.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel?.SearchFocusRequested += OnSearchFocusRequested;
        _viewModel?.GoToOffsetFocusRequested += OnGoToOffsetFocusRequested;
        UpdateRecentFileEntries();
    }

    public void SetModalOverlayVisible(bool visible) => ModalOverlay.Opacity = visible ? 1 : 0;

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_viewModel is null) return;

        switch (e.PropertyName)
        {
            case nameof(MainWindowViewModel.IsSearchVisible) when !_viewModel.IsSearchVisible:
            case nameof(MainWindowViewModel.IsGoToOffsetVisible) when !_viewModel.IsGoToOffsetVisible:
                Dispatcher.UIThread.Post(() => HexView.Focus());
                break;
            case nameof(MainWindowViewModel.RecentFilePaths):
                UpdateRecentFileEntries();
                break;
        }
    }

    private void OnFileMenuOpened(object? sender, RoutedEventArgs e)
    {
        if (e.Source == FileMenu)
            _viewModel?.RefreshRecentFiles();
    }

    // Entries are reused because removing the clicked item while its command runs keeps the menu from closing.
    private void UpdateRecentFileEntries()
    {
        var paths = _viewModel?.RecentFilePaths ?? [];
        while (_recentFileEntries.Count > paths.Count)
        {
            RecentFilesMenu.Items.Remove(_recentFileEntries[^1]);
            _recentFileEntries.RemoveAt(_recentFileEntries.Count - 1);
        }

        for (var i = 0; i < paths.Count; i++)
        {
            if (i == _recentFileEntries.Count)
            {
                var added = new MenuItem();
                RecentFilesMenu.Items.Insert(i, added);
                _recentFileEntries.Add(added);
            }

            var entry = _recentFileEntries[i];
            entry.Header = RecentFileHeader(i + 1, paths[i]);
            entry.Command = _viewModel!.OpenRecentFileCommand;
            entry.CommandParameter = paths[i];
            ToolTip.SetTip(entry, paths[i]);
        }
    }

    private static string RecentFileHeader(int number, string path) =>
        $"{(number == 10 ? "1_0" : $"_{number}")} {PathAbbreviation.Shorten(path, RecentFileHeaderMaxPathLength).Replace("_", "__")}";

    private void OnOverlayBarPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != BoundsProperty && e.Property != IsVisibleProperty) return;

        var bottom = 0.0;
        foreach (var bar in (Control[])[SearchBar, GoToOffsetBar])
        {
            if (bar.IsVisible && bar.TranslatePoint(new Point(0, bar.Bounds.Height), HexView) is { } point)
                bottom = Math.Max(bottom, point.Y);
        }
        HexView.TopOverlayHeight = bottom;
    }

    private void OnStructureTreeTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm
            && e.Source is Visual source
            && source.FindAncestorOfType<Button>(includeSelf: true) is null
            && source.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is StructureTreeItem item)
        {
            vm.SelectStructureItemRange(item);
        }
    }

    private void OnSearchFocusRequested(object? sender, EventArgs e)
        => Dispatcher.UIThread.Post(() => { SearchTextBox.Focus(); SearchTextBox.SelectAll(); });

    private void OnGoToOffsetFocusRequested(object? sender, EventArgs e)
        => Dispatcher.UIThread.Post(() => { GoToOffsetTextBox.Focus(); GoToOffsetTextBox.SelectAll(); });

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        try
        {
            base.OnClosing(e);

            if (_isClosingConfirmed)
                return;

            if (DataContext is not MainWindowViewModel vm)
                return;

            if (!vm.IsSaving && vm.Document is not { IsModified: true })
                return;

            e.Cancel = true;

            if (_isCloseInProgress)
                return;

            _isCloseInProgress = true;
            try
            {
                if (!await vm.PrepareCloseAsync())
                    return;

                _isClosingConfirmed = true;
                Close();
            }
            finally
            {
                _isCloseInProgress = false;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
        }
    }

    private void OnSearchTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        if (e.Key == Key.Enter)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                vm.FindPreviousCommand.Execute(null);
            else
                vm.FindNextCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnGoToOffsetTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        if (e.Key == Key.Enter)
        {
            vm.GoToOffsetCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnByteModified(object? sender, ByteModifiedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.OnByteModified(e.Index, e.Value, e.CursorPositionAfter, e.IsInsert, e.Part);
        }
    }

    private void OnBytesDeleted(object? sender, BytesDeletedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.OnBytesDeleted(e.Index, e.Count, e.CursorPositionAfter);
        }
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRestoreClick(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private static void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    private async void OnOpenedOpenStartupFile(object? sender, EventArgs e)
    {
        try
        {
            if (StartupFilePath is { } path && DataContext is MainWindowViewModel vm)
                await vm.OpenFileAsync(path);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
        }
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        try
        {
            if (DataContext is not MainWindowViewModel vm)
                return;

            var files = e.DataTransfer.TryGetFiles()?.OfType<IStorageFile>().ToList();
            if (files is not { Count: > 0 })
                return;

            if (files[0].TryGetLocalPath() is not { } path)
                return;

            await vm.OpenFileAsync(path);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
        }
    }
}
