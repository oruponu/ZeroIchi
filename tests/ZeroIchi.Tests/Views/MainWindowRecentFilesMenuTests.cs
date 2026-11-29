using Avalonia.Controls;
using Avalonia.Threading;
using System.Text;
using ZeroIchi.Models;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowRecentFilesMenuTests
{
    static MainWindowRecentFilesMenuTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static (MainWindow Window, MainWindowViewModel Vm, InMemoryRecentFilesStore Store) Create(params string[] files)
    {
        var store = new InMemoryRecentFilesStore { Files = files };
        var vm = ViewModelTestFactory.CreateViewModel(recentFiles: new RecentFiles(store));
        return (new MainWindow { DataContext = vm }, vm, store);
    }

    private static MenuItem RecentFilesMenu(MainWindow window) => window.FindControl<MenuItem>("RecentFilesMenu")!;

    private static List<MenuItem> FileEntries(MainWindow window) =>
        RecentFilesMenu(window).Items.TakeWhile(item => item is not Separator).Cast<MenuItem>().ToList();

    [Fact]
    public Task Entries_ShowThePathsWithNumberedAccessKeys() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create(@"C:\a.bin", @"C:\b.bin");

        var entries = FileEntries(window);

        Assert.Equal([@"_1 C:\a.bin", @"_2 C:\b.bin"], entries.Select(entry => (string?)entry.Header));
        Assert.All(entries, entry => Assert.Same(vm.OpenRecentFileCommand, entry.Command));
        Assert.Equal([@"C:\a.bin", @"C:\b.bin"], entries.Select(entry => entry.CommandParameter));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Entries_EscapeUnderscoresInThePath() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, _, _) = Create(@"C:\my_data\a_b.bin");

        Assert.Equal(@"_1 C:\my__data\a__b.bin", FileEntries(window)[0].Header);
        return Task.CompletedTask;
    });

    [Fact]
    public Task LongPath_IsShortenedWithTheFullPathInTheToolTip() => HeadlessTestApp.RunAsync(() =>
    {
        const string path = @"C:\Users\takumi\AppData\Local\Temp\claude\1d970eae2333a581\591fa7fe-6701-4a21-b490-9b14bea54625\scratchpad\gui\sample.png";
        var (window, _, _) = Create(path);

        var entry = FileEntries(window)[0];

        Assert.Equal(@"_1 C:\Users\…\scratchpad\gui\sample.png", entry.Header);
        Assert.Equal(path, ToolTip.GetTip(entry));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TenthEntry_UsesZeroAsTheAccessKey() => HeadlessTestApp.RunAsync(() =>
    {
        var files = Enumerable.Range(1, RecentFiles.MaxCount).Select(i => $@"C:\{i}.bin").ToArray();
        var (window, _, _) = Create(files);

        Assert.Equal(@"1_0 C:\10.bin", FileEntries(window)[9].Header);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Menu_IsDisabledWhileTheListIsEmpty() => HeadlessTestApp.RunAsync(() =>
    {
        var (window, vm, _) = Create(@"C:\a.bin");
        Assert.True(RecentFilesMenu(window).IsEnabled);

        vm.ClearRecentFilesCommand.Execute(null);

        Assert.False(RecentFilesMenu(window).IsEnabled);
        Assert.Empty(FileEntries(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task OpeningAnEntry_KeepsTheClickedItemInTheMenuSoTheMenuCanClose() => HeadlessTestApp.RunAsync(async () =>
    {
        var path = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, [1, 2, 3]);
        var (window, vm, _) = Create(@"C:\a.bin", path);
        try
        {
            var clicked = FileEntries(window)[1];

            clicked.Command!.Execute(clicked.CommandParameter);

            Assert.Equal(path, vm.Document!.FilePath);
            Assert.Same(RecentFilesMenu(window), clicked.Parent);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
            File.Delete(path);
        }
    });

    [Fact]
    public Task OpeningTheFileMenu_ReloadsTheList() => HeadlessTestApp.RunAsync(async () =>
    {
        var (window, _, store) = Create(@"C:\a.bin");
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            store.Files = [@"C:\other.bin", @"C:\a.bin"];

            window.FindControl<MenuItem>("FileMenu")!.IsSubMenuOpen = true;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal([@"C:\other.bin", @"C:\a.bin"], FileEntries(window).Select(entry => entry.CommandParameter));
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(window);
        }
    });
}
