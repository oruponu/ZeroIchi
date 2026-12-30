using System.ComponentModel;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Models.Text;
using ZeroIchi.ViewModels;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.ViewModels;

public sealed class MainWindowViewModelBytesPerLineTests
{
    private static (MainWindowViewModel Vm, StubSettingsStore Store, StubDialogService Dialog) Create(AppSettings loaded)
    {
        var store = new StubSettingsStore { Loaded = loaded };
        var dialog = new StubDialogService();
        return (CreateViewModel(dialog, settings: new SettingsManager(store)), store, dialog);
    }

    [Theory]
    [InlineData(8, true, false, false)]
    [InlineData(16, false, true, false)]
    [InlineData(32, false, false, true)]
    public void BytesPerLine_StartsFromTheSavedSetting(int saved, bool isEight, bool isSixteen, bool isThirtyTwo)
    {
        var (vm, _, _) = Create(new AppSettings { BytesPerLine = saved });

        Assert.Equal(saved, vm.BytesPerLine);
        Assert.Equal(isEight, vm.IsEightBytesPerLine);
        Assert.Equal(isSixteen, vm.IsSixteenBytesPerLine);
        Assert.Equal(isThirtyTwo, vm.IsThirtyTwoBytesPerLine);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(24)]
    [InlineData(64)]
    public void BytesPerLine_UnsupportedSetting_Is16(int saved)
    {
        var (vm, _, _) = Create(new AppSettings { BytesPerLine = saved });

        Assert.Equal(16, vm.BytesPerLine);
        Assert.True(vm.IsSixteenBytesPerLine);
    }

    [Fact]
    public async Task SetBytesPerLine_ChangesAndSavesTheSetting()
    {
        var loaded = new AppSettings { Language = "ja", TextEncoding = TextColumnEncoding.Utf8 };
        var (vm, store, _) = Create(loaded);
        var changed = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.SetBytesPerLineCommand.ExecuteAsync(32);

        Assert.Equal(32, vm.BytesPerLine);
        Assert.Equal(loaded with { BytesPerLine = 32 }, store.Saved);
        Assert.Equal(1, store.SaveCount);
        Assert.Contains(nameof(MainWindowViewModel.IsEightBytesPerLine), changed);
        Assert.Contains(nameof(MainWindowViewModel.IsSixteenBytesPerLine), changed);
        Assert.Contains(nameof(MainWindowViewModel.IsThirtyTwoBytesPerLine), changed);
    }

    [Fact]
    public async Task SetBytesPerLine_SameValue_DoesNotSave()
    {
        var (vm, store, _) = Create(AppSettings.Default);

        await vm.SetBytesPerLineCommand.ExecuteAsync(16);

        Assert.Equal(0, store.SaveCount);
    }

    [Fact]
    public async Task SetBytesPerLine_SaveFails_ShowsTheErrorAndKeepsTheNewValue()
    {
        var (vm, store, dialog) = Create(AppSettings.Default);
        store.FailSave = true;

        await vm.SetBytesPerLineCommand.ExecuteAsync(32);

        Assert.Equal(32, vm.BytesPerLine);
        var error = Assert.Single(dialog.Errors);
        Assert.Equal(Strings.SettingsSaveFailed, error.Message);
    }
}
