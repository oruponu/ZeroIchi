using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowDragDropTests : IDisposable
{
    private const DragDropEffects AllEffects = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;

    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    private static Task RunAsync(Func<MainWindow, MainWindowViewModel, Task> test, bool whileADialogIsOpen = false)
        => HeadlessTestApp.RunAsync(async () =>
        {
            var vm = CreateViewModel();
            var window = new MainWindow { DataContext = vm };
            window.Show();
            var dialog = new Window();
            if (whileADialogIsOpen)
                _ = dialog.ShowDialog(window);
            Dispatcher.UIThread.RunJobs();
            try
            {
                await test(window, vm);
            }
            finally
            {
                if (whileADialogIsOpen)
                    await HeadlessTestApp.CloseAsync(dialog);
                await HeadlessTestApp.CloseAsync(window);
                await vm.DisposeDocumentAsync();
            }
        });

    private static DragDropEffects? Drag(MainWindow window, RawDragEventType type, IDataTransfer data)
    {
        DragDropEffects? effects = null;
        var routedEvent = type == RawDragEventType.DragEnter ? DragDrop.DragEnterEvent : DragDrop.DragOverEvent;
        window.AddHandler(routedEvent, (_, e) => effects = e.DragEffects, handledEventsToo: true);

        window.DragDrop(new Point(100, 100), RawDragEventType.DragEnter, data, AllEffects);
        if (type == RawDragEventType.DragOver)
            window.DragDrop(new Point(120, 100), RawDragEventType.DragOver, data, AllEffects);

        return effects;
    }

    private static void Drop(MainWindow window, IDataTransfer data)
    {
        window.DragDrop(new Point(100, 100), RawDragEventType.DragEnter, data, AllEffects);
        window.DragDrop(new Point(100, 100), RawDragEventType.Drop, data, AllEffects);
    }

    private async Task<IDataTransfer> CreateFileDataAsync(MainWindow window)
    {
        var file = await window.StorageProvider.TryGetFileFromPathAsync(_path);
        Assert.NotNull(file);
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create<IStorageItem>(DataFormat.File, file));
        return data;
    }

    [Theory]
    [InlineData(RawDragEventType.DragEnter)]
    [InlineData(RawDragEventType.DragOver)]
    public Task DraggingText_IsNotAccepted(RawDragEventType type) => RunAsync((window, _) =>
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(DataFormat.Text, "text"));

        Assert.Equal(DragDropEffects.None, Drag(window, type, data));
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(RawDragEventType.DragEnter)]
    [InlineData(RawDragEventType.DragOver)]
    public Task DraggingAFile_IsAcceptedAsCopy(RawDragEventType type) => RunAsync(async (window, _) =>
        Assert.Equal(DragDropEffects.Copy, Drag(window, type, await CreateFileDataAsync(window))));

    [Theory]
    [InlineData(RawDragEventType.DragEnter)]
    [InlineData(RawDragEventType.DragOver)]
    public Task DraggingAFile_WhileADialogIsOpen_IsNotAccepted(RawDragEventType type) => RunAsync(async (window, _) =>
        Assert.Equal(DragDropEffects.None, Drag(window, type, await CreateFileDataAsync(window))), whileADialogIsOpen: true);

    [Fact]
    public Task DroppingAFile_OpensIt() => RunAsync(async (window, vm) =>
    {
        Drop(window, await CreateFileDataAsync(window));

        await HeadlessTestApp.WaitUntilAsync(() => vm.Document?.FilePath == _path);
    });

    [Fact]
    public Task DroppingAFile_WhileADialogIsOpen_DoesNotOpenIt() => RunAsync(async (window, vm) =>
    {
        var document = vm.Document;

        Drop(window, await CreateFileDataAsync(window));
        Dispatcher.UIThread.RunJobs();

        Assert.Same(document, vm.Document);
    }, whileADialogIsOpen: true);
}
