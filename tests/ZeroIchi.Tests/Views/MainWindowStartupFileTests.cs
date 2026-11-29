using Avalonia.Threading;
using ZeroIchi.Services;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowStartupFileTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public MainWindowStartupFileTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private static async Task ShowAsync(MainWindow window, MainWindowViewModel vm, string startupFilePath, Func<Task> assert)
    {
        window.DataContext = vm;
        window.StartupFilePath = startupFilePath;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            await assert();
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(window);
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public Task StartupFile_IsOpenedWhenTheWindowOpens() => HeadlessTestApp.RunAsync(async () =>
    {
        var path = Path.Combine(_tempDir, "data.bin");
        File.WriteAllBytes(path, [1, 2, 3]);
        var vm = ViewModelTestFactory.CreateViewModel();

        await ShowAsync(new MainWindow(), vm, path, async () =>
        {
            await HeadlessTestApp.WaitUntilAsync(() => vm.Document?.FilePath == path);

            Assert.Equal(3, vm.Document!.Buffer.Length);
        });
    });

    [Fact]
    public Task MissingStartupFile_ShowsAnErrorAndKeepsTheNewDocument() => HeadlessTestApp.RunAsync(async () =>
    {
        var path = Path.Combine(_tempDir, "missing.bin");
        var dialog = new ErrorRecordingDialogService();
        var vm = ViewModelTestFactory.CreateViewModel(dialog);

        await ShowAsync(new MainWindow(), vm, path, async () =>
        {
            await HeadlessTestApp.WaitUntilAsync(() => dialog.ErrorCount > 0);

            Assert.Equal(1, dialog.ErrorCount);
            Assert.True(vm.Document!.IsNew);
        });
    });

    private sealed class ErrorRecordingDialogService : IDialogService
    {
        public int ErrorCount { get; private set; }

        public Task<string?> PickOpenFileAsync(string title) => Task.FromResult<string?>(null);
        public Task<string?> PickSaveFileAsync(string title, string? suggestedFileName) => Task.FromResult<string?>(null);
        public Task<SaveChangesResult> ShowSaveChangesDialogAsync(string fileName) => Task.FromResult(SaveChangesResult.Discard);

        public Task ShowErrorAsync(string message, string detail)
        {
            ErrorCount++;
            return Task.CompletedTask;
        }

        public Task ShowSettingsAsync() => Task.CompletedTask;
        public Task ShowAboutAsync() => Task.CompletedTask;
    }
}
