using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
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
    private static readonly Color MacOSBackgroundColor = Color.FromUInt32(0xFF202020);

    private bool _isClosingConfirmed;
    private bool _isCloseInProgress;
    private MainWindowViewModel? _viewModel;
    private readonly List<MenuItem> _recentFileEntries = [];
    private readonly Dictionary<ShellCommand, EditCommandRouter> _editRouters;
    private readonly List<(ShellCommand Command, KeyBinding Binding)> _viewModelKeyBindings = [];
    private readonly ICommand _closeWindowCommand;
    private readonly ICommand _minimizeCommand;
    private readonly ICommand _zoomCommand;
    private readonly ICommand _increaseFontSizeCommand;
    private readonly ICommand _decreaseFontSizeCommand;
    private readonly ICommand _resetFontSizeCommand;

    public string? StartupFilePath { get; set; }

    internal bool IsMacOS { get; }

    internal SidePanels SidePanels { get; }

    public MainWindow() : this(OperatingSystem.IsMacOS(), OperatingSystem.IsLinux())
    {
    }

    internal MainWindow(bool isMacOS, bool isLinux = false)
    {
        IsMacOS = isMacOS;
        _closeWindowCommand = new RelayCommand(Close);
        _minimizeCommand = new RelayCommand(() => WindowState = WindowState.Minimized);
        _zoomCommand = new RelayCommand(ToggleMaximized);
        _increaseFontSizeCommand = new RelayCommand(() => HexView.FontSize = EditorFontSize.Change(HexView.FontSize, 1));
        _decreaseFontSizeCommand = new RelayCommand(() => HexView.FontSize = EditorFontSize.Change(HexView.FontSize, -1));
        _resetFontSizeCommand = new RelayCommand(() => HexView.FontSize = EditorFontSize.Default);
        _editRouters = CreateEditRouters();
        InitializeComponent();
        IncreaseFontSizeItem.Command = _increaseFontSizeCommand;
        DecreaseFontSizeItem.Command = _decreaseFontSizeCommand;
        ResetFontSizeItem.Command = _resetFontSizeCommand;
        SidePanels = new SidePanels(PanelGrid, StructurePane, StructureGrip, InspectorPane, InspectorGrip, HexView);
        _ = new SearchResultsSplitter(EditorGrid, SearchResultsPane, SearchResultsGrip);
        _ = new SearchResultsSelection(SearchResultsPane, SearchResultsList, HexView);
        HexView.UsesMacKeys = isMacOS;
        HexView.AddHandler(HexViewControl.ByteModifiedEvent, OnByteModified);
        HexView.AddHandler(HexViewControl.BytesDeletedEvent, OnBytesDeleted);
        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        SearchTextBox.KeyDown += OnSearchTextBoxKeyDown;
        GoToOffsetTextBox.KeyDown += OnGoToOffsetTextBoxKeyDown;
        SearchBar.PropertyChanged += OnBarPropertyChanged;
        GoToOffsetBar.PropertyChanged += OnBarPropertyChanged;
        SearchResultsPane.PropertyChanged += OnBarPropertyChanged;
        SearchResultsGrip.GettingFocus += CancelPointerFocus;
        StructureTreeList.Tapped += OnStructureTreeTapped;
        StructureTreeList.ContainerClearing += OnStructureTreeContainerClearing;
        InspectorList.GettingFocus += CancelPointerFocus;
        CollapseStructureButton.GettingFocus += CancelPointerFocus;
        CollapseStructureButton.Click += OnCollapseStructureButtonClick;
        InsertModeIndicator.Tapped += OnInsertModeIndicatorTapped;
        FileMenu.SubmenuOpened += OnFileMenuOpened;
        Opened += (_, _) => HexView.Focus();
        Opened += OnOpenedOpenStartupFile;

        AddHandler(GotFocusEvent, (_, _) => NotifyEditRouters(), handledEventsToo: true);
        AddHandler(LostFocusEvent, (_, _) => NotifyEditRouters(), handledEventsToo: true);
        AddShortcutKeyBindings();

        if (IsMacOS)
            UseMacOSAppearance();
        if (isLinux)
            UseLinuxAppearance();
    }

    private void UseMacOSAppearance()
    {
        // After a dialog closes, the menu bar shows only the application menu, and a title highlighted by the
        // shortcut that opened the dialog stays highlighted. Exporting the items anew, once the platform has
        // made this window's menu current again, draws the menu bar correctly.
        Activated += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (NativeMenu.GetMenu(this) is { } menu)
                MacMenuBuilder.RenewMenuBar(menu);
        });
        MainMenu.IsVisible = false;
        CaptionButtons.IsVisible = false;
        TransparencyLevelHint = [WindowTransparencyLevel.None];
        Background = new SolidColorBrush(MacOSBackgroundColor);
        MacAppearance.Apply(this);
    }

    private void UseLinuxAppearance()
    {
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        // Avalonia looks up the theme of the drawn decorations only when it creates them, so they are created anew
        ExtendClientAreaToDecorationsHint = false;
        Styles.Add(new LinuxStyles());
        ExtendClientAreaToDecorationsHint = true;
        // The frame and the shadow take their space from the content
        var inset = (Thickness)this.FindResource("WindowContentInset")!;
        Width += inset.Left + inset.Right;
        Height += inset.Top + inset.Bottom;
        LinuxFrameExtents.Attach(this);
        LinuxTitleBar.Attach(TitleBar, BeginMoveDrag, ToggleMaximized);
    }

    internal ICommand ResolveCommand(ShellCommand command)
    {
        if (IsMacOS && _editRouters.TryGetValue(command, out var router))
            return router;

        if (WindowCommand(command) is { } windowCommand)
            return windowCommand;

        return DataContext is MainWindowViewModel vm
            ? ViewModelCommand(vm, command)
            : throw new InvalidOperationException("The window has no view model to resolve commands from.");
    }

    private ICommand? WindowCommand(ShellCommand command) => command switch
    {
        ShellCommand.CloseWindow => _closeWindowCommand,
        ShellCommand.Minimize => _minimizeCommand,
        ShellCommand.Zoom => _zoomCommand,
        ShellCommand.IncreaseFontSize => _increaseFontSizeCommand,
        ShellCommand.DecreaseFontSize => _decreaseFontSizeCommand,
        ShellCommand.ResetFontSize => _resetFontSizeCommand,
        _ => null,
    };

    private static ICommand ViewModelCommand(MainWindowViewModel vm, ShellCommand command) => command switch
    {
        ShellCommand.NewFile => vm.NewFileCommand,
        ShellCommand.OpenFile => vm.OpenFileCommand,
        ShellCommand.SaveFile => vm.SaveFileCommand,
        ShellCommand.SaveAsFile => vm.SaveAsFileCommand,
        ShellCommand.Undo => vm.UndoCommand,
        ShellCommand.Redo => vm.RedoCommand,
        ShellCommand.Cut => vm.CutCommand,
        ShellCommand.Copy => vm.CopyCommand,
        ShellCommand.Paste => vm.PasteCommand,
        ShellCommand.SelectAll => vm.SelectAllCommand,
        ShellCommand.ToggleInsertMode => vm.ToggleInsertModeCommand,
        ShellCommand.OpenSearch => vm.OpenSearchCommand,
        ShellCommand.FindNext => vm.FindNextCommand,
        ShellCommand.FindPrevious => vm.FindPreviousCommand,
        ShellCommand.OpenGoToOffset => vm.OpenGoToOffsetCommand,
        ShellCommand.ToggleStructureTree => vm.ToggleStructureTreeCommand,
        ShellCommand.ToggleInspector => vm.ToggleInspectorCommand,
        ShellCommand.ShowSettings => vm.ShowSettingsCommand,
        ShellCommand.CloseOverlay => vm.CloseOverlayCommand,
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "The command is not bound to the view model."),
    };

    private Dictionary<ShellCommand, EditCommandRouter> CreateEditRouters()
    {
        EditCommandRouter Create(ShellCommand command, Func<MainWindowViewModel, bool>? documentEnabled, Action<TextBox>? textBoxAction) =>
            new(() => _viewModel is { } vm ? ViewModelCommand(vm, command) : null,
                documentEnabled is null ? null : () => _viewModel is { } vm && documentEnabled(vm),
                textBoxAction,
                () => FocusManager?.GetFocusedElement());

        return new()
        {
            [ShellCommand.Undo] = Create(ShellCommand.Undo, vm => vm.CanUndo, textBox => textBox.Undo()),
            [ShellCommand.Redo] = Create(ShellCommand.Redo, vm => vm.CanRedo, textBox => textBox.Redo()),
            [ShellCommand.Cut] = Create(ShellCommand.Cut, null, textBox => textBox.Cut()),
            [ShellCommand.Copy] = Create(ShellCommand.Copy, null, textBox => textBox.Copy()),
            [ShellCommand.Paste] = Create(ShellCommand.Paste, null, textBox => textBox.Paste()),
            [ShellCommand.SelectAll] = Create(ShellCommand.SelectAll, null, textBox => textBox.SelectAll()),
            [ShellCommand.ToggleInsertMode] = Create(ShellCommand.ToggleInsertMode, null, null),
        };
    }

    private void NotifyEditRouters()
    {
        foreach (var router in _editRouters.Values)
            router.NotifyStateChanged();
    }

    // On macOS the native menu handles the shortcuts it shows, so binding them here too could run them twice.
    private void AddShortcutKeyBindings()
    {
        foreach (var (command, gesture) in ShortcutMap.For(IsMacOS))
        {
            if (IsMacOS && command != ShellCommand.CloseOverlay && gesture.Equals(ShortcutMap.Primary(command, IsMacOS)))
                continue;

            var binding = new KeyBinding { Gesture = gesture };
            if (ShortcutMap.IsEditCommand(command))
            {
                // Window KeyBindings are evaluated before a focused TextBox handles the key itself.
                binding.Command = new TextInputAwareCommand(
                    () => _viewModel is { } vm ? ViewModelCommand(vm, command) : null,
                    () => FocusManager?.GetFocusedElement());
            }
            else if (WindowCommand(command) is { } windowCommand)
            {
                binding.Command = windowCommand;
            }
            else
            {
                _viewModelKeyBindings.Add((command, binding));
            }
            KeyBindings.Add(binding);
        }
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
        foreach (var (command, binding) in _viewModelKeyBindings)
        {
            if (_viewModel is { } vm)
                binding.Command = ViewModelCommand(vm, command);
            else
                binding.ClearValue(KeyBinding.CommandProperty);
        }
        NotifyEditRouters();
        UpdateRecentFileEntries();
        if (IsMacOS)
            UpdateNativeMenu();
    }

    private void UpdateNativeMenu()
    {
        if (_viewModel is { } vm)
            NativeMenu.SetMenu(this, MacMenuBuilder.BuildWindowMenu(this, vm));
        else
            ClearValue(NativeMenu.MenuProperty);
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
            case nameof(MainWindowViewModel.CanUndo):
            case nameof(MainWindowViewModel.CanRedo):
                NotifyEditRouters();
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

    private void OnBarPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsVisibleProperty || !e.GetNewValue<bool>()) return;

        var isCursorRowVisible = HexView.IsCursorRowVisible;
        var height = HexView.Bounds.Height;
        UpdateLayout();
        if (isCursorRowVisible && HexView.Bounds.Height < height)
            HexView.ScrollToCursorRow();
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

    // Recycled containers keep the DataContext, which would keep the old tree alive
    private static void OnStructureTreeContainerClearing(object? sender, ContainerClearingEventArgs e)
        => e.Container.ClearValue(DataContextProperty);

    // Raised before the command, which removes the focused row and disables the button
    private void OnCollapseStructureButtonClick(object? sender, RoutedEventArgs e)
    {
        if (!StructureTreeList.IsKeyboardFocusWithin && !CollapseStructureButton.IsFocused) return;

        Dispatcher.UIThread.Post(() =>
        {
            var index = Math.Max(0, StructureTreeList.SelectedIndex);
            StructureTreeList.ScrollIntoView(index);
            if (StructureTreeList.ContainerFromIndex(index)?.Focus() != true)
                HexView.Focus();
        });
    }

    private static void CancelPointerFocus(object? sender, FocusChangingEventArgs e)
    {
        if (e.NavigationMethod == NavigationMethod.Pointer)
            e.TryCancel();
    }

    private static void OnInspectorRowToolTipOpening(object? sender, CancelRoutedEventArgs e) =>
        e.Cancel = !((Button)sender!).GetVisualDescendants().OfType<TextBlock>()
            .Any(text => text.TextLayout.TextLines[0].HasCollapsed);

    private void OnInsertModeIndicatorTapped(object? sender, TappedEventArgs e)
        => (DataContext as MainWindowViewModel)?.ToggleInsertModeCommand.Execute(null);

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

    private void OnMaximizeRestoreClick(object? sender, RoutedEventArgs e) => ToggleMaximized();

    private void ToggleMaximized()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = AcceptsDrop(e.DataTransfer) ? DragDropEffects.Copy : DragDropEffects.None;

    // On macOS and Linux, drops still reach a window that a dialog blocks
    private bool AcceptsDrop(IDataTransfer data) =>
        data.Contains(DataFormat.File) && !OwnedWindows.Any(window => window.IsDialog);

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
            if (DataContext is not MainWindowViewModel vm || !AcceptsDrop(e.DataTransfer))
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
