using System.Text;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Controls;

// macOS raises text input for a key pressed with Command or Control, after the key down.
[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlModifierKeyTests : IDisposable
{
    static HexViewControlModifierKeyTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public HexViewControlModifierKeyTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private async Task<byte> RunAsync(bool macKeys, bool asciiPane, Action<MainWindow> input)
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
            window.HexView.Focus();
            if (asciiPane)
                Press(window, Key.Tab, RawInputModifiers.None);
            input(window);
            Dispatcher.UIThread.RunJobs();
            return vm.Document!.Buffer.SliceToArray(0, 1)[0];
        }
        finally
        {
            await vm.DisposeDocumentAsync();
            window.Close();
        }
    }

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers, string? text = null)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        if (text is not null)
            window.KeyTextInput(text);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
    }

    private Task<byte> TypeAsync(bool macKeys, bool asciiPane, Key key, RawInputModifiers modifiers, string text) =>
        RunAsync(macKeys, asciiPane, window => Press(window, key, modifiers, text));

    [Theory]
    [InlineData(true, false, RawInputModifiers.Meta)]
    [InlineData(true, false, RawInputModifiers.Control)]
    [InlineData(true, false, RawInputModifiers.Control | RawInputModifiers.Shift)]
    [InlineData(true, false, RawInputModifiers.Meta | RawInputModifiers.Control)]
    [InlineData(true, false, RawInputModifiers.Control | RawInputModifiers.Alt)]
    [InlineData(true, true, RawInputModifiers.Meta)]
    [InlineData(true, true, RawInputModifiers.Control)]
    [InlineData(false, false, RawInputModifiers.Control)]
    [InlineData(false, true, RawInputModifiers.Control)]
    [InlineData(false, false, RawInputModifiers.Meta)]
    public Task CommandOrControlHeld_DoesNotEditBytes(bool macKeys, bool asciiPane, RawInputModifiers modifiers) =>
        HeadlessTestApp.RunAsync(async () =>
            Assert.Equal(0, await TypeAsync(macKeys, asciiPane, Key.D, modifiers, "d")));

    [Theory]
    [InlineData(true, false, RawInputModifiers.None, "d", 0xD0)]
    [InlineData(true, false, RawInputModifiers.Shift, "D", 0xD0)]
    [InlineData(true, true, RawInputModifiers.None, "d", 0x64)]
    [InlineData(false, false, RawInputModifiers.None, "d", 0xD0)]
    [InlineData(false, true, RawInputModifiers.Shift, "D", 0x44)]
    public Task TypingWithoutCommandOrControl_EditsBytes(
        bool macKeys, bool asciiPane, RawInputModifiers modifiers, string text, int expected) =>
        HeadlessTestApp.RunAsync(async () =>
            Assert.Equal(expected, await TypeAsync(macKeys, asciiPane, Key.D, modifiers, text)));

    // Option+¥ types a backslash on a Japanese Mac keyboard
    [Fact]
    public Task OptionCharacter_OnMac_EditsBytes() => HeadlessTestApp.RunAsync(async () =>
        Assert.Equal((byte)'\\', await TypeAsync(true, true, Key.OemBackslash, RawInputModifiers.Alt, "\\")));

    // Windows reports AltGr as Control+Alt
    [Fact]
    public Task AltGrCharacter_WithoutMacKeys_EditsBytes() => HeadlessTestApp.RunAsync(async () =>
        Assert.Equal((byte)'@', await TypeAsync(false, true, Key.Q, RawInputModifiers.Control | RawInputModifiers.Alt, "@")));

    [Fact]
    public Task TypingAfterAShortcut_EditsBytes() => HeadlessTestApp.RunAsync(async () =>
        Assert.Equal(0xD0, await RunAsync(true, false, window =>
        {
            Press(window, Key.Left, RawInputModifiers.Meta);
            Press(window, Key.D, RawInputModifiers.None, "d");
        })));
}
