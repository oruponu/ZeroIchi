using ZeroIchi.Models;
using ZeroIchi.Services;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Tests;

internal static class ViewModelTestFactory
{
    public static MainWindowViewModel CreateViewModel(
        IDialogService? dialog = null, IClipboardService? clipboard = null, RecentFiles? recentFiles = null) =>
        new(dialog ?? new StubDialogService(), clipboard ?? new StubClipboardService(), new StubWindowService(),
            recentFiles ?? CreateRecentFiles());

    public static RecentFiles CreateRecentFiles() => new(new InMemoryRecentFilesStore());
}
