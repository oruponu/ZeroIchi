using ZeroIchi.Models;
using ZeroIchi.Services;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Tests;

internal static class ViewModelTestFactory
{
    public static MainWindowViewModel CreateViewModel(
        IDialogService? dialog = null, IClipboardService? clipboard = null, RecentFiles? recentFiles = null,
        SettingsManager? settings = null) =>
        new(dialog ?? new StubDialogService(), clipboard ?? new StubClipboardService(), new StubWindowService(),
            recentFiles ?? CreateRecentFiles(), settings ?? CreateSettings());

    public static RecentFiles CreateRecentFiles() => new(new InMemoryRecentFilesStore());

    public static SettingsManager CreateSettings(AppSettings? loaded = null) =>
        new(new StubSettingsStore { Loaded = loaded ?? AppSettings.Default });
}
