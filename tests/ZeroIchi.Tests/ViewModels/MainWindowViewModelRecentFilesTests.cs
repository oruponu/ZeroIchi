using System.Text;
using ZeroIchi.Models;
using ZeroIchi.Services;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Tests.ViewModels;

public sealed class MainWindowViewModelRecentFilesTests : IDisposable
{
    static MainWindowViewModelRecentFilesTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));
    private readonly InMemoryRecentFilesStore _store = new();
    private readonly RecordingDialogService _dialog = new();

    public MainWindowViewModelRecentFilesTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private MainWindowViewModel CreateViewModel() =>
        ViewModelTestFactory.CreateViewModel(_dialog, recentFiles: new RecentFiles(_store));

    private string CreateTestFile(string name)
    {
        var path = Path.Combine(_tempDir, name);
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }

    [Fact]
    public void RecentFilePaths_StartsWithTheSavedList()
    {
        _store.Files = [@"C:\a.bin"];

        var vm = CreateViewModel();

        Assert.Equal([@"C:\a.bin"], vm.RecentFilePaths);
        Assert.True(vm.HasRecentFiles);
    }

    [Fact]
    public async Task OpenFile_AddsThePathFirst()
    {
        _store.Files = [@"C:\a.bin"];
        var path = CreateTestFile("data.bin");
        var vm = CreateViewModel();

        await vm.OpenFileAsync(path);
        try
        {
            Assert.Equal([path, @"C:\a.bin"], vm.RecentFilePaths);
            Assert.Equal([path, @"C:\a.bin"], _store.Files);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task OpenFile_Fails_DoesNotAddThePath()
    {
        var vm = CreateViewModel();

        await vm.OpenFileAsync(Path.Combine(_tempDir, "missing.bin"));

        Assert.Empty(vm.RecentFilePaths);
        Assert.False(vm.HasRecentFiles);
    }

    [Fact]
    public async Task SaveAs_AddsTheNewPathFirst()
    {
        var path = CreateTestFile("data.bin");
        var target = Path.Combine(_tempDir, "copy.bin");
        _dialog.SaveFilePath = target;
        var vm = CreateViewModel();
        await vm.OpenFileAsync(path);
        try
        {
            vm.OnByteModified(0, 0xFF, cursorPositionAfter: 1);

            await vm.SaveAsFileCommand.ExecuteAsync(null);

            Assert.Equal([target, path], vm.RecentFilePaths);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task OpenRecentFile_OpensTheFileAndMovesItFirst()
    {
        var path = CreateTestFile("data.bin");
        _store.Files = [@"C:\a.bin", path];
        var vm = CreateViewModel();

        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        try
        {
            Assert.Equal(path, vm.Document!.FilePath);
            Assert.Equal([path, @"C:\a.bin"], vm.RecentFilePaths);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
        }
    }

    [Fact]
    public async Task OpenRecentFile_MissingFile_ShowsAnErrorAndRemovesIt()
    {
        var missing = Path.Combine(_tempDir, "missing.bin");
        _store.Files = [missing, @"C:\a.bin"];
        var vm = CreateViewModel();

        await vm.OpenRecentFileCommand.ExecuteAsync(missing);

        Assert.Equal(1, _dialog.ErrorCount);
        Assert.Equal([@"C:\a.bin"], vm.RecentFilePaths);
        Assert.Equal([@"C:\a.bin"], _store.Files);
    }

    [Fact]
    public async Task OpenRecentFile_DiscardCancelled_KeepsTheEntryWhereItWas()
    {
        var path = CreateTestFile("data.bin");
        _store.Files = [@"C:\a.bin", path];
        _dialog.SaveChangesAnswer = SaveChangesResult.Cancel;
        var vm = CreateViewModel();
        vm.OnByteModified(0, 0xFF, cursorPositionAfter: 1);

        await vm.OpenRecentFileCommand.ExecuteAsync(path);

        Assert.True(vm.Document!.IsNew);
        Assert.Equal([@"C:\a.bin", path], vm.RecentFilePaths);
    }

    [Fact]
    public void ClearRecentFiles_EmptiesTheList()
    {
        _store.Files = [@"C:\a.bin", @"C:\b.bin"];
        var vm = CreateViewModel();

        vm.ClearRecentFilesCommand.Execute(null);

        Assert.Empty(vm.RecentFilePaths);
        Assert.False(vm.HasRecentFiles);
        Assert.Empty(_store.Files);
    }

    [Fact]
    public void RefreshRecentFiles_PicksUpEntriesSavedByAnotherWindow()
    {
        var vm = CreateViewModel();
        _store.Files = [@"C:\other.bin"];

        vm.RefreshRecentFiles();

        Assert.Equal([@"C:\other.bin"], vm.RecentFilePaths);
        Assert.True(vm.HasRecentFiles);
    }

    private sealed class RecordingDialogService : IDialogService
    {
        public SaveChangesResult SaveChangesAnswer { get; set; } = SaveChangesResult.Discard;
        public string? SaveFilePath { get; set; }
        public int ErrorCount { get; private set; }

        public Task<string?> PickOpenFileAsync(string title) => Task.FromResult<string?>(null);
        public Task<string?> PickSaveFileAsync(string title, string? suggestedFileName) => Task.FromResult(SaveFilePath);
        public Task<SaveChangesResult> ShowSaveChangesDialogAsync(string fileName) => Task.FromResult(SaveChangesAnswer);

        public Task ShowErrorAsync(string message, string detail)
        {
            ErrorCount++;
            return Task.CompletedTask;
        }

        public Task ShowSettingsAsync() => Task.CompletedTask;
        public Task ShowAboutAsync() => Task.CompletedTask;
    }
}
