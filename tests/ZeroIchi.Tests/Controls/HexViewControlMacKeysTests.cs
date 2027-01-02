using System.Text;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlMacKeysTests : IDisposable
{
    static HexViewControlMacKeysTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public HexViewControlMacKeysTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private async Task Run(bool macKeys, long cursor, Key key, RawInputModifiers modifiers, Action<MainWindowViewModel> assert)
    {
        var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, new byte[32]);
        var vm = CreateViewModel();
        await vm.OpenFileAsync(path);
        var window = new MainWindow(isMacOS: false) { DataContext = vm, Width = 900, Height = 400 };
        window.HexView.UsesMacKeys = macKeys;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            vm.CursorPosition = cursor;
            Dispatcher.UIThread.RunJobs();
            window.HexView.Focus();
            window.KeyPress(key, modifiers, PhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();
            assert(vm);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
            window.Close();
        }
    }

    [Fact]
    public Task MetaLeft_MovesToLineStart() => HeadlessTestApp.RunAsync(() =>
        Run(true, 20, Key.Left, RawInputModifiers.Meta, vm => Assert.Equal(16, vm.CursorPosition)));

    [Fact]
    public Task MetaRight_MovesToLineEnd() => HeadlessTestApp.RunAsync(() =>
        Run(true, 20, Key.Right, RawInputModifiers.Meta, vm => Assert.Equal(31, vm.CursorPosition)));

    [Fact]
    public Task MetaUp_MovesToFileStart() => HeadlessTestApp.RunAsync(() =>
        Run(true, 20, Key.Up, RawInputModifiers.Meta, vm => Assert.Equal(0, vm.CursorPosition)));

    [Fact]
    public Task MetaDown_MovesToFileEnd() => HeadlessTestApp.RunAsync(() =>
        Run(true, 20, Key.Down, RawInputModifiers.Meta, vm => Assert.Equal(32, vm.CursorPosition)));

    [Fact]
    public Task ShiftMetaDown_ExtendsSelection() => HeadlessTestApp.RunAsync(() =>
        Run(true, 4, Key.Down, RawInputModifiers.Meta | RawInputModifiers.Shift, vm =>
        {
            Assert.Equal(4, vm.SelectionStart);
            Assert.Equal(28, vm.SelectionLength);
        }));

    [Fact]
    public Task MetaHome_MovesToFileStart() => HeadlessTestApp.RunAsync(() =>
        Run(true, 20, Key.Home, RawInputModifiers.Meta, vm => Assert.Equal(0, vm.CursorPosition)));

    [Fact]
    public Task ControlHome_OnMac_MovesToLineStartOnly() => HeadlessTestApp.RunAsync(() =>
        Run(true, 20, Key.Home, RawInputModifiers.Control, vm => Assert.Equal(16, vm.CursorPosition)));

    [Fact]
    public Task WithoutMacKeys_MetaLeft_MovesOneByte() => HeadlessTestApp.RunAsync(() =>
        Run(false, 20, Key.Left, RawInputModifiers.Meta, vm => Assert.Equal(19, vm.CursorPosition)));
}
