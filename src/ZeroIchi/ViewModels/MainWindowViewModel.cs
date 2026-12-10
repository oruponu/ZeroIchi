using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.FileStructure;
using ZeroIchi.Models.FileTypes;
using ZeroIchi.Models.Text;
using ZeroIchi.Services;

namespace ZeroIchi.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private const int ClipboardTextMaxBytes = 16 * 1024 * 1024;

    private readonly IDialogService _dialog;
    private readonly IClipboardService _clipboard;
    private readonly IWindowService _window;
    private readonly RecentFiles _recentFiles;
    private readonly SettingsManager _settings;

    private bool _isSyncingSelection;
    private int _replacingDocumentCount;
    private Func<string>? _statusBarPositionFormat;

    public MainWindowViewModel(IDialogService dialog, IClipboardService clipboard, IWindowService window,
        RecentFiles recentFiles, SettingsManager settings)
    {
        _dialog = dialog;
        _clipboard = clipboard;
        _window = window;
        _recentFiles = recentFiles;
        _settings = settings;
        TextEncoding = settings.Current.TextEncoding;
        RecentFilePaths = recentFiles.Items;
        Document = BinaryDocument.CreateNew();
        UpdateTitle();
        Localizer.Instance.CultureChanged += OnCultureChanged;
    }

    private void OnCultureChanged(object? sender, EventArgs e)
    {
        if (_goToOffsetErrorFormat is { } goToOffsetError) GoToOffsetError = goToOffsetError();
        if (_searchStatusFormat is { } searchStatus) SearchStatusText = searchStatus();
        if (_statusBarPositionFormat is { } statusBarPosition) StatusBarPositionText = statusBarPosition();
        if (_shownSaveProgress is { } saveProgress) SaveProgressText = saveProgress.Text;
        UpdateTitle();
        OnPropertyChanged(nameof(GoToOffsetError));
        OnPropertyChanged(nameof(SearchStatusText));
        OnPropertyChanged(nameof(StatusBarPositionText));
        OnPropertyChanged(nameof(SaveProgressText));

        foreach (var item in StructureTreeItems)
            item.RefreshText();
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    [NotifyCanExecuteChangedFor(nameof(CutCommand))]
    public partial BinaryDocument? Document { get; set; }

    [ObservableProperty]
    public partial bool IsSaving { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewFileCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenFileCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenRecentFileCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveFileCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveAsFileCommand))]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    [NotifyCanExecuteChangedFor(nameof(RedoCommand))]
    [NotifyCanExecuteChangedFor(nameof(CutCommand))]
    [NotifyCanExecuteChangedFor(nameof(PasteCommand))]
    public partial bool IsBusy { get; private set; }

    internal Task SaveCompletion { get; private set; } = Task.CompletedTask;

    internal TimeSpan SaveBusyDelay { get; init; } = TimeSpan.FromMilliseconds(300);

    internal TimeSpan SaveProgressInterval { get; init; } = TimeSpan.FromMilliseconds(100);

    [ObservableProperty]
    public partial string SaveProgressText { get; private set; } = "";

    [ObservableProperty]
    public partial bool CanUndo { get; set; }

    [ObservableProperty]
    public partial bool CanRedo { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    [NotifyCanExecuteChangedFor(nameof(CutCommand))]
    public partial int DataVersion { get; set; }

    [ObservableProperty]
    public partial long CursorPosition { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    [NotifyCanExecuteChangedFor(nameof(CutCommand))]
    public partial long SelectionStart { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    [NotifyCanExecuteChangedFor(nameof(CutCommand))]
    public partial long SelectionLength { get; set; }

    [ObservableProperty]
    public partial string StatusBarPositionText { get; private set; } = "00000000";

    [ObservableProperty]
    public partial string StatusBarFileTypeText { get; set; } = "";

    [ObservableProperty]
    public partial string StatusBarSizeText { get; set; } = "0 B";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CloseOverlayCommand))]
    public partial bool IsGoToOffsetVisible { get; set; }

    [ObservableProperty]
    public partial string GoToOffsetText { get; set; } = "";

    [ObservableProperty]
    public partial string GoToOffsetError { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsHexGoToOffset { get; set; } = true;

    [ObservableProperty]
    public partial bool IsInsertMode { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CloseOverlayCommand))]
    public partial bool IsSearchVisible { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsHexSearch { get; set; } = true;

    [ObservableProperty]
    public partial long[] SearchMatchOffsets { get; set; } = [];

    [ObservableProperty]
    public partial int SearchMatchLength { get; set; }

    [ObservableProperty]
    public partial int CurrentSearchMatchIndex { get; set; } = -1;

    [ObservableProperty]
    public partial long CurrentSearchMatchOffset { get; set; } = -1;

    [ObservableProperty]
    public partial string SearchStatusText { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    [ObservableProperty]
    public partial bool IsStructureTreeVisible { get; set; } = true;

    public ObservableCollection<StructureTreeItem> StructureTreeItems { get; } = [];

    [ObservableProperty]
    public partial StructureColorMap? StructureColors { get; set; }

    [ObservableProperty]
    public partial bool IsStructureParsing { get; set; }

    [ObservableProperty]
    public partial StructureTreeItem? SelectedStructureItem { get; set; }

    [ObservableProperty]
    public partial bool IsInspectorVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool IsInspectorBigEndian { get; set; }

    public ObservableCollection<InspectorRow> InspectorRows { get; } = [];

    [RelayCommand]
    private void ToggleStructureTree()
    {
        IsStructureTreeVisible = !IsStructureTreeVisible;
    }

    [RelayCommand]
    private void ToggleInspector()
    {
        IsInspectorVisible = !IsInspectorVisible;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAsciiTextEncoding), nameof(IsUtf8TextEncoding))]
    public partial TextColumnEncoding TextEncoding { get; private set; }

    public bool IsAsciiTextEncoding => TextEncoding == TextColumnEncoding.Ascii;

    public bool IsUtf8TextEncoding => TextEncoding == TextColumnEncoding.Utf8;

    [RelayCommand]
    private async Task SetTextEncodingAsync(TextColumnEncoding value)
    {
        if (value == TextEncoding) return;

        TextEncoding = value;
        _settings.Change(_settings.Current with { TextEncoding = value });
        try
        {
            _settings.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialog.ShowErrorAsync(Strings.SettingsSaveFailed, ex.Message);
        }
    }

    [RelayCommand]
    private Task ShowSettingsAsync() => _dialog.ShowSettingsAsync();

    [RelayCommand]
    private Task ShowAboutAsync() => _dialog.ShowAboutAsync();

    partial void OnCursorPositionChanged(long value)
    {
        EndPendingNibble();
        UpdateStatusBar();
        UpdateInspector();
        if (!_isSyncingSelection)
            SyncStructureTreeSelection(value);
    }

    partial void OnIsSavingChanged(bool value) => UpdateIsBusy();

    private void UpdateIsBusy() => IsBusy = IsSaving || _replacingDocumentCount > 0;

    partial void OnIsBusyChanged(bool value)
    {
        EndPendingNibble();
        UpdateUndoRedoState();
    }

    partial void OnIsInsertModeChanged(bool value) => EndPendingNibble();

    partial void OnSelectionStartChanged(long value) => UpdateStatusBar();
    partial void OnSelectionLengthChanged(long value) => UpdateStatusBar();

    partial void OnDocumentChanged(BinaryDocument? oldValue, BinaryDocument? newValue)
    {
        EndPendingNibble();
        if (oldValue is not null)
            oldValue.Changed -= OnDocumentContentChanged;
        if (newValue is not null)
            newValue.Changed += OnDocumentContentChanged;

        if (newValue?.Buffer is not { Length: > 0 })
            StatusBarFileTypeText = "";
        ClearStructure();
        ScheduleStructureUpdate(immediate: true);
        UpdateStatusBar();
        UpdateInspector();
    }

    private void OnDocumentContentChanged(object? sender, EventArgs e)
    {
        ClearSearchResults();
        DataVersion++;
        UpdateUndoRedoState();
        UpdateTitle();
    }

    partial void OnDataVersionChanged(int value)
    {
        ScheduleStructureUpdate(immediate: false);
        UpdateStatusBar();
        UpdateInspector();
    }

    private void UpdateStatusBar()
    {
        var buffer = Document?.Buffer;
        if (buffer is null)
        {
            SetStatusBarPosition(null);
            StatusBarFileTypeText = "";
            StatusBarSizeText = "";
            return;
        }

        if (SelectionLength > 1)
        {
            var start = $"{SelectionStart:X8}";
            var end = $"{SelectionStart + SelectionLength - 1:X8}";
            var length = SelectionLength;
            SetStatusBarPosition(() => string.Format(CultureInfo.CurrentCulture, Strings.StatusBarSelection, start, end, length));
        }
        else
        {
            var position = $"{CursorPosition:X8}";
            SetStatusBarPosition(() => position);
        }

        StatusBarSizeText = FileSizeText.Format(buffer.Length);
    }

    private void SetStatusBarPosition(Func<string>? format)
    {
        _statusBarPositionFormat = format;
        StatusBarPositionText = format?.Invoke() ?? "";
    }

    private void UpdateFileType(ByteBuffer buffer) =>
        StatusBarFileTypeText = FileTypeDetector.Default.Detect(buffer)?.Extension ?? "";

    internal static void WarmUpFileTypeDetection() => FileTypeDetector.Default.Detect(new ArrayByteBuffer(new byte[1024]));

    internal async Task PauseBackgroundWorkAsync()
    {
        await Task.WhenAll(PauseStructureUpdatesAsync(), PauseSearchAsync());
    }

    internal void ResumeBackgroundWork()
    {
        ResumeStructureUpdates();
        ResumeSearch();
    }

    // Avalonia bindings cache the old Document, so release Data explicitly
    private async Task ReplaceDocumentAsync(BinaryDocument newDocument)
    {
        _replacingDocumentCount++;
        UpdateIsBusy();
        try
        {
            await PauseBackgroundWorkAsync();
            try
            {
                var oldDocument = Document;
                Document = newDocument;
                oldDocument?.Dispose();

                CursorPosition = 0;
                SelectionStart = 0;
                SelectionLength = 0;
                UpdateUndoRedoState();
                UpdateTitle();
                ClearSearchResults();
            }
            finally
            {
                ResumeBackgroundWork();
            }
        }
        finally
        {
            _replacingDocumentCount--;
            UpdateIsBusy();
        }
    }
}
