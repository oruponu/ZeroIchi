using System.Globalization;
using System.Text;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Models.Text;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Tests.ViewModels;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowViewModelSearchEncodingTests : IDisposable
{
    private const long Utf8Offset = 0x10;
    private const long ShiftJisOffset = 0x21;
    private const long Utf16LeOffset = 0x30;
    private const long Utf16BeOffset = 0x41;

    static MainWindowViewModelSearchEncodingTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));
    private int _searchCount;

    public MainWindowViewModelSearchEncodingTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private Task RunAsync(TextColumnEncoding encoding, Func<MainWindowViewModel, Task> test) => HeadlessTestApp.RunAsync(async () =>
    {
        var bytes = new byte[0x60];
        Encoding.UTF8.GetBytes("東京").CopyTo(bytes, Utf8Offset);
        Encoding.GetEncoding(932).GetBytes("東京").CopyTo(bytes, ShiftJisOffset);
        Encoding.Unicode.GetBytes("東京").CopyTo(bytes, Utf16LeOffset);
        Encoding.BigEndianUnicode.GetBytes("東京").CopyTo(bytes, Utf16BeOffset);
        var path = Path.Combine(_tempDir, "a.bin");
        File.WriteAllBytes(path, bytes);

        var vm = ViewModelTestFactory.CreateViewModel(
            settings: ViewModelTestFactory.CreateSettings(new AppSettings { TextEncoding = encoding }));
        vm.SearchFlushInterval = TimeSpan.FromMilliseconds(10);
        vm.SearchSource = snapshot =>
        {
            _searchCount++;
            return snapshot;
        };
        await vm.OpenFileAsync(path);
        vm.OpenSearchCommand.Execute(null);
        try
        {
            await test(vm);
        }
        finally
        {
            await vm.SearchUpdate;
            await vm.DisposeDocumentAsync();
        }
    });

    private static async Task SearchAsync(MainWindowViewModel vm, string text, bool isHex = false)
    {
        vm.IsHexSearch = isHex;
        vm.SearchText = text;
        await vm.SearchUpdate;
    }

    private static async Task SetEncodingAsync(MainWindowViewModel vm, TextColumnEncoding encoding)
    {
        await vm.SetTextEncodingCommand.ExecuteAsync(encoding);
        await vm.SearchUpdate;
    }

    [Theory]
    [InlineData(TextColumnEncoding.Ascii, "UTF-8", Utf8Offset, 6)]
    [InlineData(TextColumnEncoding.Utf8, "UTF-8", Utf8Offset, 6)]
    [InlineData(TextColumnEncoding.ShiftJis, "Shift_JIS", ShiftJisOffset, 4)]
    [InlineData(TextColumnEncoding.Utf16Le, "UTF-16 LE", Utf16LeOffset, 4)]
    [InlineData(TextColumnEncoding.Utf16Be, "UTF-16 BE", Utf16BeOffset, 4)]
    public Task Search_UsesTheEncodingOfTheTextColumn(TextColumnEncoding encoding, string name, long offset, int length) =>
        RunAsync(encoding, async vm =>
        {
            Assert.Equal(name, vm.SearchEncodingName);

            await SearchAsync(vm, "東京");

            Assert.Equal([offset], vm.SearchMatchOffsets);
            Assert.Equal(offset, vm.CursorPosition);
            Assert.Equal(length, vm.SelectionLength);
        });

    [Fact]
    public Task ChangingTheEncoding_SearchesForTheSameTextAgain() => RunAsync(TextColumnEncoding.Utf8, async vm =>
    {
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        await SearchAsync(vm, "東京");

        await SetEncodingAsync(vm, TextColumnEncoding.ShiftJis);

        Assert.Contains(nameof(MainWindowViewModel.SearchEncodingName), names);
        Assert.Equal("東京", vm.SearchText);
        Assert.Equal([ShiftJisOffset], vm.SearchMatchOffsets);
        Assert.Equal("1/1", vm.SearchStatusText);
        Assert.Equal(2, _searchCount);
    });

    [Theory]
    [InlineData(TextColumnEncoding.Ascii, TextColumnEncoding.Utf8, false)]
    [InlineData(TextColumnEncoding.Utf8, TextColumnEncoding.ShiftJis, true)]
    public Task ChangingTheEncoding_WhenTheBytesStayTheSame_KeepsTheResults(
        TextColumnEncoding from, TextColumnEncoding to, bool isHex) => RunAsync(from, async vm =>
    {
        await SearchAsync(vm, isHex ? "93 8C" : "東京", isHex);
        vm.CursorPosition = 0;

        await SetEncodingAsync(vm, to);

        Assert.Equal(1, _searchCount);
        Assert.Single(vm.SearchMatchOffsets);
        Assert.Equal(0, vm.CursorPosition);
    });

    [Fact]
    public Task ChangingTheEncoding_WhileTheSearchIsClosed_SearchesOnTheNextFind() => RunAsync(TextColumnEncoding.Utf8, async vm =>
    {
        await SearchAsync(vm, "東京");
        vm.CloseSearchCommand.Execute(null);

        await SetEncodingAsync(vm, TextColumnEncoding.Utf16Be);
        Assert.Equal(1, _searchCount);
        Assert.Empty(vm.SearchMatchOffsets);

        vm.FindNextCommand.Execute(null);
        await vm.SearchUpdate;
        Assert.Equal([Utf16BeOffset], vm.SearchMatchOffsets);
    });

    [Fact]
    public Task TextTheEncodingLacks_ShowsAnErrorUntilTheEncodingChanges() => RunAsync(TextColumnEncoding.ShiftJis, async vm =>
    {
        await SearchAsync(vm, "東京");

        await SearchAsync(vm, "東京🗼");
        Assert.Equal("Shift_JIS にない文字", vm.SearchStatusText);
        Assert.Empty(vm.SearchMatchOffsets);

        try
        {
            Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo("en-US"));
            Assert.Equal("Not in Shift_JIS", vm.SearchStatusText);
        }
        finally
        {
            Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo("ja"));
        }

        await SetEncodingAsync(vm, TextColumnEncoding.Utf16Le);
        Assert.Equal("0/0", vm.SearchStatusText);
    });

    [Fact]
    public Task SwitchingTheMode_ConvertsWithTheEncodingOfTheTextColumn() => RunAsync(TextColumnEncoding.ShiftJis, async vm =>
    {
        await SearchAsync(vm, "93 8C 8B 9E", isHex: true);

        vm.IsHexSearch = false;
        await vm.SearchUpdate;

        Assert.Equal("東京", vm.SearchText);
        Assert.Equal([ShiftJisOffset], vm.SearchMatchOffsets);
    });

    [Fact]
    public Task SwitchingTheMode_AfterTheEncodingChanged_KeepsTheBytesSearchedFor() => RunAsync(TextColumnEncoding.Utf8, async vm =>
    {
        await SearchAsync(vm, "57 41 56 45", isHex: true);
        vm.IsHexSearch = false;
        Assert.Equal("WAVE", vm.SearchText);

        await SetEncodingAsync(vm, TextColumnEncoding.Utf16Le);
        vm.IsHexSearch = true;

        Assert.Equal("57 00 41 00 56 00 45 00", vm.SearchText);
    });

    [Fact]
    public Task SwitchingTheMode_AfterBytesCouldNotBeRead_ReadsThemInTheNewEncoding() => RunAsync(TextColumnEncoding.Utf8, async vm =>
    {
        await SearchAsync(vm, "93 8C 8B 9E", isHex: true);
        vm.IsHexSearch = false;
        Assert.Equal("93 8C 8B 9E", vm.SearchText);

        await SetEncodingAsync(vm, TextColumnEncoding.ShiftJis);
        vm.IsHexSearch = true;
        Assert.Equal("93 8C 8B 9E", vm.SearchText);
        vm.IsHexSearch = false;

        Assert.Equal("東京", vm.SearchText);
    });

    [Fact]
    public Task SwitchingTheMode_WithTextTheEncodingLacks_KeepsTheText() => RunAsync(TextColumnEncoding.ShiftJis, async vm =>
    {
        await SearchAsync(vm, "🗼");

        vm.IsHexSearch = true;
        Assert.Equal("🗼", vm.SearchText);
        Assert.Equal("無効な 16 進数", vm.SearchStatusText);

        vm.IsHexSearch = false;
        Assert.Equal("🗼", vm.SearchText);
    });
}
