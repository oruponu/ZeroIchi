using System.ComponentModel;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Models.Text;
using ZeroIchi.ViewModels;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.ViewModels;

public sealed class MainWindowViewModelTextEncodingTests
{
    private static (MainWindowViewModel Vm, StubSettingsStore Store, StubDialogService Dialog) Create(AppSettings loaded)
    {
        var store = new StubSettingsStore { Loaded = loaded };
        var dialog = new StubDialogService();
        return (CreateViewModel(dialog, settings: new SettingsManager(store)), store, dialog);
    }

    [Fact]
    public void TextEncoding_StartsFromTheSavedSetting()
    {
        var (vm, _, _) = Create(new AppSettings { TextEncoding = TextColumnEncoding.Utf8 });

        Assert.Equal(TextColumnEncoding.Utf8, vm.TextEncoding);
        Assert.True(vm.IsUtf8TextEncoding);
        Assert.False(vm.IsAsciiTextEncoding);
    }

    [Theory]
    [InlineData(TextColumnEncoding.Ascii, nameof(MainWindowViewModel.IsAsciiTextEncoding))]
    [InlineData(TextColumnEncoding.Utf8, nameof(MainWindowViewModel.IsUtf8TextEncoding))]
    [InlineData(TextColumnEncoding.ShiftJis, nameof(MainWindowViewModel.IsShiftJisTextEncoding))]
    [InlineData(TextColumnEncoding.Utf16Le, nameof(MainWindowViewModel.IsUtf16LeTextEncoding))]
    [InlineData(TextColumnEncoding.Utf16Be, nameof(MainWindowViewModel.IsUtf16BeTextEncoding))]
    public void TextEncoding_SetsOnlyItsOwnFlag(TextColumnEncoding encoding, string expected)
    {
        var (vm, _, _) = Create(new AppSettings { TextEncoding = encoding });
        (string Name, bool Value)[] flags =
        [
            (nameof(vm.IsAsciiTextEncoding), vm.IsAsciiTextEncoding),
            (nameof(vm.IsUtf8TextEncoding), vm.IsUtf8TextEncoding),
            (nameof(vm.IsShiftJisTextEncoding), vm.IsShiftJisTextEncoding),
            (nameof(vm.IsUtf16LeTextEncoding), vm.IsUtf16LeTextEncoding),
            (nameof(vm.IsUtf16BeTextEncoding), vm.IsUtf16BeTextEncoding),
        ];

        Assert.Equal([expected], flags.Where(flag => flag.Value).Select(flag => flag.Name));
    }

    [Fact]
    public void TextEncoding_DefaultsToAscii()
    {
        var (vm, _, _) = Create(AppSettings.Default);

        Assert.Equal(TextColumnEncoding.Ascii, vm.TextEncoding);
        Assert.True(vm.IsAsciiTextEncoding);
        Assert.False(vm.IsUtf8TextEncoding);
    }

    [Fact]
    public async Task SetTextEncoding_ChangesAndSavesTheSetting()
    {
        var (vm, store, _) = Create(new AppSettings { Language = "ja" });
        var changed = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.SetTextEncodingCommand.ExecuteAsync(TextColumnEncoding.Utf8);

        Assert.Equal(TextColumnEncoding.Utf8, vm.TextEncoding);
        Assert.Equal(new AppSettings { Language = "ja", TextEncoding = TextColumnEncoding.Utf8 }, store.Saved);
        Assert.Equal(1, store.SaveCount);
        Assert.Contains(nameof(MainWindowViewModel.IsUtf8TextEncoding), changed);
        Assert.Contains(nameof(MainWindowViewModel.IsAsciiTextEncoding), changed);
    }

    [Fact]
    public async Task SetTextEncoding_SameValue_DoesNotSave()
    {
        var (vm, store, _) = Create(AppSettings.Default);

        await vm.SetTextEncodingCommand.ExecuteAsync(TextColumnEncoding.Ascii);

        Assert.Equal(0, store.SaveCount);
    }

    [Fact]
    public async Task SetTextEncoding_SaveFails_ShowsTheErrorAndKeepsTheNewEncoding()
    {
        var (vm, store, dialog) = Create(AppSettings.Default);
        store.FailSave = true;

        await vm.SetTextEncodingCommand.ExecuteAsync(TextColumnEncoding.Utf8);

        Assert.Equal(TextColumnEncoding.Utf8, vm.TextEncoding);
        var error = Assert.Single(dialog.Errors);
        Assert.Equal(Strings.SettingsSaveFailed, error.Message);
    }
}
