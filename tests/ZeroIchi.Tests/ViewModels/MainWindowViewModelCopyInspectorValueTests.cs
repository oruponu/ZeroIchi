using System.Runtime.InteropServices;
using ZeroIchi.ViewModels;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.ViewModels;

public sealed class MainWindowViewModelCopyInspectorValueTests
{
    private const string Copied = "クリップボードにコピーしました";
    private const string CopyFailed = "クリップボードにコピーできませんでした";

    private static readonly TimeSpan Never = TimeSpan.FromHours(1);

    private readonly StubClipboardService _clipboard = new();

    private MainWindowViewModel CreateViewModelWith(TimeSpan clipboardStatusDuration)
    {
        var vm = CreateViewModel(clipboard: _clipboard);
        vm.ClipboardStatusDuration = clipboardStatusDuration;
        return vm;
    }

    private static async Task WaitUntilStatusHidesAsync(MainWindowViewModel vm)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (vm.ClipboardStatusText.Length > 0)
        {
            Assert.True(DateTime.UtcNow < deadline, "The clipboard status is still shown.");
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task Copy_PutsTheValueOnTheClipboard()
    {
        var vm = CreateViewModelWith(Never);

        await vm.CopyInspectorValueCommand.ExecuteAsync("44100");

        Assert.Equal("44100", _clipboard.Text);
        Assert.Equal(Copied, vm.ClipboardStatusText);
    }

    [Fact]
    public void Copy_WithoutAValue_IsDisabled()
    {
        var vm = CreateViewModelWith(Never);

        Assert.False(vm.CopyInspectorValueCommand.CanExecute(null));
        Assert.True(vm.CopyInspectorValueCommand.CanExecute(" "));
    }

    [Theory]
    [InlineData(typeof(COMException))]
    [InlineData(typeof(TimeoutException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(OperationCanceledException))]
    public async Task Copy_WhenTheClipboardIsUnavailable_ShowsTheFailure(Type exceptionType)
    {
        var vm = CreateViewModelWith(Never);
        _clipboard.SetTextResults.Enqueue(Task.FromException((Exception)Activator.CreateInstance(exceptionType)!));

        await vm.CopyInspectorValueCommand.ExecuteAsync("1");

        Assert.Equal(CopyFailed, vm.ClipboardStatusText);
    }

    [Fact]
    public async Task Copy_WhileAnotherIsRunning_KeepsTheLastValue()
    {
        var vm = CreateViewModelWith(Never);
        var firstWrite = new TaskCompletionSource();
        _clipboard.SetTextResults.Enqueue(firstWrite.Task);

        var first = vm.CopyInspectorValueCommand.ExecuteAsync("1");
        Assert.True(vm.CopyInspectorValueCommand.CanExecute("2"));
        var second = vm.CopyInspectorValueCommand.ExecuteAsync("2");
        firstWrite.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal("2", _clipboard.Text);
    }

    [Fact]
    public async Task Copy_AfterAFailedCopy_ShowsTheSuccess()
    {
        var vm = CreateViewModelWith(Never);
        var firstWrite = new TaskCompletionSource();
        _clipboard.SetTextResults.Enqueue(firstWrite.Task);

        var first = vm.CopyInspectorValueCommand.ExecuteAsync("1");
        var second = vm.CopyInspectorValueCommand.ExecuteAsync("2");
        firstWrite.SetException(new COMException("OpenClipboard failed."));
        await Task.WhenAll(first, second);

        Assert.Equal("2", _clipboard.Text);
        Assert.Equal(Copied, vm.ClipboardStatusText);
    }

    [Fact]
    public async Task ClipboardStatus_HidesAfterTheDuration()
    {
        var vm = CreateViewModelWith(TimeSpan.FromMilliseconds(50));

        await vm.CopyInspectorValueCommand.ExecuteAsync("1");
        Assert.NotEmpty(vm.ClipboardStatusText);

        await WaitUntilStatusHidesAsync(vm);
    }

    [Fact]
    public async Task ClipboardStatus_WhenCopyingAgain_StaysForTheNewDuration()
    {
        var vm = CreateViewModelWith(TimeSpan.FromMilliseconds(100));
        await vm.CopyInspectorValueCommand.ExecuteAsync("1");

        vm.ClipboardStatusDuration = Never;
        await vm.CopyInspectorValueCommand.ExecuteAsync("2");
        await Task.Delay(300);

        Assert.NotEmpty(vm.ClipboardStatusText);
    }
}
