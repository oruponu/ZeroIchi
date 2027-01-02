using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.Search;
using ZeroIchi.Models.Text;

namespace ZeroIchi.ViewModels;

public partial class MainWindowViewModel
{
    private const int MaxSearchMatches = 100_000;

    private CancellationTokenSource? _searchCts;
    private Task _searchTail = Task.CompletedTask;
    private SearchMatchSet? _searchSet;
    private long _searchStart;
    private bool _searchSwapped;
    private (SearchDirection Direction, long From)? _pendingSearchMove;
    private int _searchPauseCount;
    private SearchDirection? _pausedSearchDirection;
    private string? _searchTextBeforeModeSwitch;
    private bool _isConvertingSearchText;
    private Func<string>? _searchStatusFormat;
    private Func<string>? _goToOffsetErrorFormat;

    internal TimeSpan SearchFlushInterval { get; set; } = TimeSpan.FromMilliseconds(100);

    internal TimeSpan SearchBusyDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    internal Func<ByteBuffer, ByteBuffer> SearchSource { get; set; } = static snapshot => snapshot;

    internal Task SearchUpdate { get; private set; } = Task.CompletedTask;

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
    [NotifyPropertyChangedFor(nameof(IsSearchResultsVisible))]
    [NotifyCanExecuteChangedFor(nameof(CloseOverlayCommand))]
    public partial bool IsSearchVisible { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearchResultsVisible))]
    public partial bool IsSearchResultsOpen { get; set; }

    public bool IsSearchResultsVisible => IsSearchVisible && IsSearchResultsOpen;

    public string SearchResultsMessage
    {
        get
        {
            if (SearchMatchOffsets.Length > 0 || Document is null || string.IsNullOrEmpty(SearchText)) return "";
            if (_searchSet is { } set) return set.IsComplete ? Strings.SearchResultsNone : "";
            return _searchStatusFormat is null ? Strings.SearchResultsCleared : "";
        }
    }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsHexSearch { get; set; } = true;

    public string SearchEncodingName => SearchEncodingNameOf(TextEncoding);

    [ObservableProperty]
    public partial long[] SearchMatchOffsets { get; set; } = [];

    [ObservableProperty]
    public partial int SearchMatchLength { get; set; }

    [ObservableProperty]
    public partial SearchResultList SearchResults { get; private set; } = SearchResultList.Empty;

    [ObservableProperty]
    public partial int CurrentSearchMatchIndex { get; set; } = -1;

    [ObservableProperty]
    public partial long CurrentSearchMatchOffset { get; set; } = -1;

    [ObservableProperty]
    public partial string SearchStatusText { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    public event EventHandler? GoToOffsetFocusRequested;

    public event EventHandler? SearchFocusRequested;

    private enum SearchDirection
    {
        Forward,
        Backward,
    }

    [RelayCommand]
    private void OpenGoToOffset()
    {
        if (IsSearchVisible) CloseSearch();
        IsGoToOffsetVisible = true;
        SetGoToOffsetError(null);
        GoToOffsetFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void CloseGoToOffset()
    {
        IsGoToOffsetVisible = false;
        GoToOffsetText = "";
        SetGoToOffsetError(null);
    }

    [RelayCommand]
    private void GoToOffset()
    {
        if (Document?.Buffer is not { } buffer)
            return;

        var text = GoToOffsetText.Trim();
        if (string.IsNullOrEmpty(text))
            return;

        if (!OffsetText.TryParse(text, IsHexGoToOffset, out var offset))
        {
            SetGoToOffsetError(() => Strings.GoToOffsetInvalid);
            return;
        }

        if (offset < 0 || offset >= buffer.Length)
        {
            var last = buffer.Length - 1;
            var range = IsHexGoToOffset ? $"{last:X}" : $"{last}";
            SetGoToOffsetError(buffer.Length == 0 ? () => Strings.GoToOffsetOutOfRangeEmpty
                : () => string.Format(CultureInfo.CurrentCulture, Strings.GoToOffsetOutOfRange, range));
            return;
        }

        CursorPosition = offset;
        SelectionStart = offset;
        SelectionLength = 1;
        CloseGoToOffset();
    }

    partial void OnIsHexGoToOffsetChanged(bool value) => SetGoToOffsetError(null);

    private void SetGoToOffsetError(Func<string>? format)
    {
        _goToOffsetErrorFormat = format;
        GoToOffsetError = format?.Invoke() ?? "";
    }

    [RelayCommand]
    private void OpenSearch()
    {
        if (IsGoToOffsetVisible) CloseGoToOffset();
        IsSearchVisible = true;
        SearchFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void CloseSearch()
    {
        IsSearchVisible = false;
        _pausedSearchDirection = null;
        ClearSearchResults();
    }

    [RelayCommand(CanExecute = nameof(CanCloseOverlay))]
    private void CloseOverlay()
    {
        if (IsGoToOffsetVisible) CloseGoToOffset();
        else if (IsSearchVisible) CloseSearch();
    }

    private bool CanCloseOverlay() => IsGoToOffsetVisible || IsSearchVisible;

    [RelayCommand]
    private void FindNext() => NavigateSearch(SearchDirection.Forward);

    [RelayCommand]
    private void FindPrevious() => NavigateSearch(SearchDirection.Backward);

    partial void OnSearchTextChanged(string value)
    {
        if (_isConvertingSearchText) return;

        _searchTextBeforeModeSwitch = null;
        StartSearch(SearchDirection.Forward);
    }

    partial void OnIsHexSearchChanged(bool value)
    {
        var text = SearchText;
        _isConvertingSearchText = true;
        SearchText = ConvertSearchText(text, value);
        _isConvertingSearchText = false;
        _searchTextBeforeModeSwitch = text;
        StartSearch(SearchDirection.Forward);
    }

    partial void OnTextEncodingChanged(TextColumnEncoding oldValue, TextColumnEncoding newValue)
    {
        if (SearchEncodingNameOf(oldValue) == SearchEncodingNameOf(newValue)) return;

        if (_searchTextBeforeModeSwitch != SearchText) _searchTextBeforeModeSwitch = null;
        SearchResults = CreateSearchResults();
        if (IsSearchVisible && !IsHexSearch) StartSearch(SearchDirection.Forward);
    }

    private static string SearchEncodingNameOf(TextColumnEncoding encoding) => encoding switch
    {
        TextColumnEncoding.ShiftJis => "Shift_JIS",
        TextColumnEncoding.Utf16Le => "UTF-16 LE",
        TextColumnEncoding.Utf16Be => "UTF-16 BE",
        _ => "UTF-8",
    };

    private string ConvertSearchText(string text, bool toHex)
    {
        if (_searchTextBeforeModeSwitch is { } original
            && (toHex ? HexText.Parse(original) is { Length: > 0 } : original != text))
        {
            return original;
        }

        return toHex ? SearchTextConverter.ToHex(text, TextEncoding) : SearchTextConverter.ToText(text, TextEncoding);
    }

    private void NavigateSearch(SearchDirection direction)
    {
        if (!IsSearchVisible)
        {
            if (string.IsNullOrEmpty(SearchText))
            {
                OpenSearch();
                return;
            }

            if (IsGoToOffsetVisible) CloseGoToOffset();
            IsSearchVisible = true;
        }

        var set = _searchSet;
        if (set is null || set is { IsComplete: true, Count: 0 })
        {
            StartSearch(direction);
            return;
        }

        _pendingSearchMove = _searchSwapped && CurrentSearchMatchOffset >= 0
            ? (direction, CurrentSearchMatchOffset)
            : InitialSearchMove(direction, _searchStart);

        if (!_searchSwapped)
            return;

        ResolvePendingSearchMove(set);
        UpdateSearchStatus(set);
    }

    private static (SearchDirection Direction, long From) InitialSearchMove(SearchDirection direction, long start) =>
        direction == SearchDirection.Forward ? (direction, start - 1) : (direction, start);

    private void ClearSearchResults()
    {
        _searchCts?.Cancel();
        _searchCts = null;
        _searchSet = null;
        _searchSwapped = false;
        _pendingSearchMove = null;
        SearchMatchOffsets = [];
        SearchMatchLength = 0;
        SearchResults = SearchResultList.Empty;
        CurrentSearchMatchOffset = -1;
        CurrentSearchMatchIndex = -1;
        SetSearchStatus(null);
        IsSearching = false;
    }

    private void StartSearch(SearchDirection direction)
    {
        _searchCts?.Cancel();
        _searchCts = null;

        var document = Document;
        if (document?.Buffer is not { } buffer || string.IsNullOrEmpty(SearchText))
        {
            ClearSearchResults();
            return;
        }

        var pattern = IsHexSearch ? HexText.Parse(SearchText) : SearchTextConverter.ToBytes(SearchText, TextEncoding);
        if (pattern is null || pattern.Length == 0)
        {
            ClearSearchResults();
            var encodingName = SearchEncodingName;
            SetSearchStatus(IsHexSearch ? () => Strings.SearchInvalidHex
                : () => string.Format(CultureInfo.CurrentCulture, Strings.SearchUnencodable, encodingName));
            return;
        }

        if (_searchSet is null) SetSearchStatus(null);

        if (_searchPauseCount > 0)
        {
            _pausedSearchDirection = direction;
            return;
        }

        var start = Math.Min(CursorPosition, buffer.Length);
        var set = new SearchMatchSet(start, buffer.Length);
        _searchSet = set;
        _searchStart = start;
        _searchSwapped = false;
        _pendingSearchMove = InitialSearchMove(direction, start);
        _searchCts = new CancellationTokenSource();
        OnPropertyChanged(nameof(SearchResultsMessage));
        SearchUpdate = RunSearchAsync(document, pattern, start, set, _searchCts.Token);
    }

    private Task PauseSearchAsync()
    {
        _searchPauseCount++;
        ClearSearchResults();
        return _searchTail;
    }

    private void ResumeSearch()
    {
        _searchPauseCount--;
        if (_searchPauseCount > 0 || _pausedSearchDirection is not { } direction) return;

        _pausedSearchDirection = null;
        if (IsSearchVisible && !string.IsNullOrEmpty(SearchText)) StartSearch(direction);
    }

    // Task.Run takes no token: cancelling before it starts would skip awaiting the previous scan
    private async Task RunSearchAsync(BinaryDocument document, byte[] pattern, long start, SearchMatchSet set,
        CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        try
        {
            var snapshot = document.CreateSequentialSnapshot();
            var source = SearchSource(snapshot);
            var reports = new ConcurrentQueue<SearchProgress>();
            var previous = _searchTail;
            var scan = Task.Run(async () =>
            {
                try
                {
                    await previous;
                    cancellationToken.ThrowIfCancellationRequested();
                    ByteSearcher.Scan(source, pattern, start, MaxSearchMatches, reports.Enqueue, cancellationToken);
                }
                finally
                {
                    snapshot.Dispose();
                }
            });
            _searchTail = scan.ContinueWith(static _ => { }, TaskScheduler.Default);

            while (true)
            {
                await Task.WhenAny(scan, Task.Delay(SearchFlushInterval, cancellationToken));
                if (cancellationToken.IsCancellationRequested || Document != document) return;

                var done = scan.IsCompleted;
                if (done) await scan;
                while (reports.TryDequeue(out var progress))
                    set.Add(progress);
                if (done) set.Complete();

                ApplySearchProgress(set, pattern.Length);
                if (set.IsComplete)
                {
                    IsSearching = false;
                    return;
                }
                if (Stopwatch.GetElapsedTime(startedAt) >= SearchBusyDelay) IsSearching = true;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (cancellationToken.IsCancellationRequested || _searchSet != set) return;
            ClearSearchResults();
            SetSearchStatus(() => Strings.SearchFailed);
        }
    }

    private void ApplySearchProgress(SearchMatchSet set, int patternLength)
    {
        if (!_searchSwapped)
        {
            if (set.Count == 0 && !set.IsComplete) return;

            _searchSwapped = true;
            SearchMatchLength = patternLength;
            CurrentSearchMatchOffset = -1;
            SearchMatchOffsets = set.ToArray();
            SearchResults = CreateSearchResults();
        }
        else if (set.Count != SearchMatchOffsets.Length)
        {
            SearchMatchOffsets = set.ToArray();
            SearchResults.Extend(SearchMatchOffsets, _searchStart);
        }

        ResolvePendingSearchMove(set);
        UpdateSearchStatus(set);
    }

    private SearchResultList CreateSearchResults() =>
        Document?.Buffer is { } buffer && SearchMatchOffsets.Length > 0
            ? new SearchResultList(buffer, SearchMatchOffsets, SearchMatchLength, TextEncoding)
            : SearchResultList.Empty;

    private void ResolvePendingSearchMove(SearchMatchSet set)
    {
        if (_pendingSearchMove is not { } move)
            return;

        var target = move.Direction == SearchDirection.Forward
            ? set.FindNext(move.From)
            : set.FindPrevious(move.From);
        if (!target.IsResolved)
            return;

        _pendingSearchMove = null;
        if (target.Offset >= 0) MoveToSearchMatch(target.Offset);
    }

    public void SelectSearchMatch(int index)
    {
        if (_searchSet is not { } set || index < 0 || index >= SearchMatchOffsets.Length) return;

        _pendingSearchMove = null;
        MoveToSearchMatch(SearchMatchOffsets[index]);
        UpdateSearchStatus(set);
    }

    private void MoveToSearchMatch(long offset)
    {
        CursorPosition = offset;
        SelectionStart = offset;
        SelectionLength = SearchMatchLength;
        CurrentSearchMatchOffset = offset;
    }

    private void UpdateSearchStatus(SearchMatchSet set)
    {
        var offsets = SearchMatchOffsets;
        var count = offsets.Length;
        var truncated = count >= MaxSearchMatches ? "+" : "";
        var index = CurrentSearchMatchOffset >= 0 ? Array.BinarySearch(offsets, CurrentSearchMatchOffset) : -1;
        if (index < 0) index = -1;
        CurrentSearchMatchIndex = index;

        var text = index >= 0 ? $"{index + 1}/{count}{truncated}"
            : count > 0 ? $"-/{count}{truncated}"
            : set.IsComplete ? "0/0" : "";
        SetSearchStatus(() => text);
    }

    private void SetSearchStatus(Func<string>? format)
    {
        _searchStatusFormat = format;
        SearchStatusText = format?.Invoke() ?? "";
        OnPropertyChanged(nameof(SearchResultsMessage));
    }

    private void RefreshSearchText()
    {
        if (_goToOffsetErrorFormat is { } goToOffsetError) GoToOffsetError = goToOffsetError();
        if (_searchStatusFormat is { } searchStatus) SearchStatusText = searchStatus();
        OnPropertyChanged(nameof(GoToOffsetError));
        OnPropertyChanged(nameof(SearchStatusText));
        OnPropertyChanged(nameof(SearchResultsMessage));
    }
}
