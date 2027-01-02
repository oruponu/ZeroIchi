using System.Globalization;
using System.Text;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Models.Text;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Tests.ViewModels;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowViewModelSearchResultsTests : IDisposable
{
    private const int ChunkSize = 65536;

    static MainWindowViewModelSearchResultsTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));
    private readonly List<GatedByteBuffer> _gates = [];

    public MainWindowViewModelSearchResultsTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private Task RunAsync(byte[] bytes, Func<MainWindowViewModel, Task> test, bool isGated = false) =>
        HeadlessTestApp.RunAsync(async () =>
        {
            var path = Path.Combine(_tempDir, "a.bin");
            File.WriteAllBytes(path, bytes);
            var vm = ViewModelTestFactory.CreateViewModel(
                settings: ViewModelTestFactory.CreateSettings(new AppSettings { TextEncoding = TextColumnEncoding.Ascii }));
            vm.SearchFlushInterval = TimeSpan.FromMilliseconds(10);
            vm.SearchSource = snapshot =>
            {
                var gate = new GatedByteBuffer(snapshot);
                if (!isGated) gate.OpenAll();
                _gates.Add(gate);
                return gate;
            };
            await vm.OpenFileAsync(path);
            try
            {
                await test(vm);
            }
            finally
            {
                foreach (var gate in _gates) gate.OpenAll();
                await vm.SearchUpdate;
                await vm.DisposeDocumentAsync();
            }
        });

    private Task RunAsync(Func<MainWindowViewModel, Task> test, bool isGated = false) =>
        RunAsync(CreateBytes(100, 10, 50), test, isGated);

    private static byte[] CreateBytes(int length, params int[] offsets)
    {
        var bytes = new byte[length];
        foreach (var offset in offsets) bytes[offset] = 0xAB;
        return bytes;
    }

    private static async Task SearchAsync(MainWindowViewModel vm, string text)
    {
        vm.SearchText = text;
        await vm.SearchUpdate;
    }

    private static Func<string> TrackMessage(MainWindowViewModel vm)
    {
        var message = vm.SearchResultsMessage;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.SearchResultsMessage)) message = vm.SearchResultsMessage;
        };
        return () => message;
    }

    private static IEnumerable<long> Offsets(MainWindowViewModel vm) => vm.SearchResults.Select(result => result.Offset);

    [Fact]
    public Task SearchResults_ListTheMatches() => RunAsync(async vm =>
    {
        Assert.Empty(vm.SearchResults);

        await SearchAsync(vm, "AB");

        Assert.Equal([10, 50], Offsets(vm));
        Assert.Equal("AB", vm.SearchResults[0].Preview.HexMatch);
    });

    [Fact]
    public Task SearchResults_GrowWhileScanning() =>
        RunAsync(CreateBytes(ChunkSize * 4, 10, ChunkSize * 2 + 10, ChunkSize * 3 + 10), async vm =>
        {
            vm.CursorPosition = ChunkSize * 2;
            vm.SearchText = "AB";
            _gates[0].Allow(1);
            await HeadlessTestApp.WaitUntilAsync(() => vm.SearchMatchOffsets.Length == 1);
            var list = vm.SearchResults;
            Assert.Equal([ChunkSize * 2 + 10], Offsets(vm));

            _gates[0].Allow(1);
            await HeadlessTestApp.WaitUntilAsync(() => vm.SearchMatchOffsets.Length == 2);
            Assert.Equal([ChunkSize * 2 + 10, ChunkSize * 3 + 10], Offsets(vm));

            _gates[0].Allow(1);
            await HeadlessTestApp.WaitUntilAsync(() => vm.SearchMatchOffsets.Length == 3);
            Assert.Equal([10, ChunkSize * 2 + 10, ChunkSize * 3 + 10], Offsets(vm));

            _gates[0].Allow(1);
            await vm.SearchUpdate;
            Assert.Equal(vm.SearchMatchOffsets, Offsets(vm));
            Assert.Same(list, vm.SearchResults);
        }, isGated: true);

    [Fact]
    public Task NewSearch_ReplacesTheList() => RunAsync(async vm =>
    {
        await SearchAsync(vm, "AB");
        var list = vm.SearchResults;

        await SearchAsync(vm, "AB 00");

        Assert.NotSame(list, vm.SearchResults);
        Assert.Equal("AB 00", vm.SearchResults[0].Preview.HexMatch);
    });

    [Fact]
    public Task Editing_ClearsTheListUntilTheNextSearch() => RunAsync(async vm =>
    {
        await SearchAsync(vm, "AB");

        vm.OnByteModified(0, 0xFF, cursorPositionAfter: 0);
        Assert.Same(SearchResultList.Empty, vm.SearchResults);

        vm.FindNextCommand.Execute(null);
        await vm.SearchUpdate;
        Assert.Equal([10, 50], Offsets(vm));
    });

    [Fact]
    public Task ChangingTheTextEncoding_RereadsTheText() => RunAsync([0x93, 0x8C, 0x8B, 0x9E], async vm =>
    {
        await SearchAsync(vm, "93 8C 8B 9E");
        Assert.Equal("....", vm.SearchResults[0].Preview.TextMatch);

        await vm.SetTextEncodingCommand.ExecuteAsync(TextColumnEncoding.ShiftJis);

        Assert.Equal("東京", vm.SearchResults[0].Preview.TextMatch);
    });

    [Fact]
    public Task SelectSearchMatch_MovesToTheMatch() => RunAsync(async vm =>
    {
        await SearchAsync(vm, "AB");

        vm.SelectSearchMatch(1);

        Assert.Equal(50, vm.CursorPosition);
        Assert.Equal((50, 1), (vm.SelectionStart, vm.SelectionLength));
        Assert.Equal(1, vm.CurrentSearchMatchIndex);
        Assert.Equal("2/2", vm.SearchStatusText);

        vm.FindNextCommand.Execute(null);
        Assert.Equal(10, vm.CursorPosition);
    });

    [Fact]
    public Task SelectSearchMatch_OutOfRange_DoesNothing() => RunAsync(async vm =>
    {
        vm.SelectSearchMatch(0);
        Assert.Equal(0, vm.CursorPosition);

        await SearchAsync(vm, "AB");
        vm.SelectSearchMatch(-1);
        vm.SelectSearchMatch(2);

        Assert.Equal(10, vm.CursorPosition);
        Assert.Equal("1/2", vm.SearchStatusText);
    });

    [Fact]
    public Task SelectSearchMatch_WhileTheNextSearchRuns_StaysThere() => RunAsync(async vm =>
    {
        vm.SearchText = "AB";
        _gates[0].OpenAll();
        await vm.SearchUpdate;

        vm.SearchText = "AB 00";
        vm.SelectSearchMatch(1);
        Assert.Equal(50, vm.CursorPosition);

        _gates[1].OpenAll();
        await vm.SearchUpdate;

        Assert.Equal(2, vm.SearchMatchLength);
        Assert.Equal(50, vm.CursorPosition);
    }, isGated: true);

    [Fact]
    public Task Visibility_FollowsTheSearchBar() => RunAsync(vm =>
    {
        var notifications = 0;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.IsSearchResultsVisible)) notifications++;
        };

        vm.IsSearchResultsOpen = true;
        Assert.False(vm.IsSearchResultsVisible);

        vm.OpenSearchCommand.Execute(null);
        Assert.True(vm.IsSearchResultsVisible);

        vm.CloseSearchCommand.Execute(null);
        Assert.False(vm.IsSearchResultsVisible);

        vm.OpenSearchCommand.Execute(null);
        Assert.True(vm.IsSearchResultsVisible);

        vm.OpenGoToOffsetCommand.Execute(null);
        Assert.False(vm.IsSearchResultsVisible);
        Assert.Equal(5, notifications);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Message_TellsWhyTheListIsEmpty() => RunAsync(async vm =>
    {
        var message = TrackMessage(vm);
        Assert.Equal("", message());

        vm.SearchText = "zz";
        Assert.Equal("", message());

        vm.SearchText = "CD";
        Assert.Equal("", message());

        _gates[0].OpenAll();
        await vm.SearchUpdate;
        Assert.Equal(Strings.SearchResultsNone, message());

        vm.SearchText = "";
        Assert.Equal("", message());
    }, isGated: true);

    [Fact]
    public Task Message_AfterEditing_StaysUntilTheNextSearchStarts() => RunAsync(async vm =>
    {
        var message = TrackMessage(vm);
        vm.SearchText = "AB";
        _gates[0].OpenAll();
        await vm.SearchUpdate;
        Assert.Equal("", message());

        vm.OnByteModified(0, 0xFF, cursorPositionAfter: 0);
        Assert.Equal(Strings.SearchResultsCleared, message());

        vm.FindNextCommand.Execute(null);
        Assert.Equal("", message());

        _gates[1].OpenAll();
        await vm.SearchUpdate;
        Assert.Equal("", message());
    }, isGated: true);

    [Fact]
    public Task Message_WithoutAFile_IsEmpty() => HeadlessTestApp.RunAsync(() =>
    {
        var vm = ViewModelTestFactory.CreateViewModel();

        vm.SearchText = "AB";

        Assert.Equal("", vm.SearchResultsMessage);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Message_FollowsTheLanguage() => RunAsync(async vm =>
    {
        await SearchAsync(vm, "CD");
        var message = TrackMessage(vm);
        try
        {
            Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo("en-US"));

            Assert.Equal("No matches", message());
        }
        finally
        {
            Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo("ja"));
        }
    });
}
