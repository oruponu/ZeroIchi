using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ZeroIchi.Models;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowFontSizeTests
{
    private static Task RunAsync(bool isMacOS, Action<MainWindow> test) => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow(isMacOS) { DataContext = CreateViewModel(), Width = 1000, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            test(window);
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(window);
        }
    });

    private static void AssertKeyChangesTheSizeOnce(MainWindow window, Key key, RawInputModifiers modifiers, double expected)
    {
        window.HexView.FontSize = 20;
        window.HexView.Focus();
        var handled = new List<bool>();
        window.AddHandler(InputElement.KeyDownEvent, (_, e) => handled.Add(e.Handled),
            RoutingStrategies.Bubble, handledEventsToo: true);

        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(expected, window.HexView.FontSize);
        Assert.True(Assert.Single(handled));
    }

    [Theory]
    [InlineData(Key.OemPlus, RawInputModifiers.Control, 21)]
    [InlineData(Key.OemPlus, RawInputModifiers.Control | RawInputModifiers.Shift, 21)]
    [InlineData(Key.Add, RawInputModifiers.Control, 21)]
    [InlineData(Key.OemMinus, RawInputModifiers.Control, 19)]
    [InlineData(Key.Subtract, RawInputModifiers.Control, 19)]
    [InlineData(Key.D0, RawInputModifiers.Control, 13)]
    [InlineData(Key.NumPad0, RawInputModifiers.Control, 13)]
    public Task Keys_ChangeTheFontSizeOnceAndAreHandled(Key key, RawInputModifiers modifiers, double expected) =>
        RunAsync(isMacOS: false, window => AssertKeyChangesTheSizeOnce(window, key, modifiers, expected));

    [Theory]
    [InlineData(Key.OemPlus, RawInputModifiers.Meta, 21)]
    [InlineData(Key.OemPlus, RawInputModifiers.Meta | RawInputModifiers.Shift, 21)]
    [InlineData(Key.Add, RawInputModifiers.Meta, 21)]
    [InlineData(Key.Subtract, RawInputModifiers.Meta, 19)]
    [InlineData(Key.NumPad0, RawInputModifiers.Meta, 13)]
    public Task MacOS_ExtraKeys_ChangeTheFontSizeOnce(Key key, RawInputModifiers modifiers, double expected) =>
        RunAsync(isMacOS: true, window => AssertKeyChangesTheSizeOnce(window, key, modifiers, expected));

    [Fact]
    public Task Keys_WorkWhileTheSearchBoxHasFocus() => RunAsync(isMacOS: false, window =>
    {
        window.ResolveCommand(ShellCommand.OpenSearch).Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput("00");
        Assert.True(window.SearchTextBox.IsFocused);

        window.KeyPress(Key.OemPlus, RawInputModifiers.Control, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(14, window.HexView.FontSize);
        Assert.Equal("00", window.SearchTextBox.Text);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ResizeCommands_StopAtTheLimits(bool isMacOS) => RunAsync(isMacOS, window =>
    {
        window.HexView.FontSize = EditorFontSize.Max;
        window.ResolveCommand(ShellCommand.IncreaseFontSize).Execute(null);
        Assert.Equal(EditorFontSize.Max, window.HexView.FontSize);

        window.HexView.FontSize = EditorFontSize.Min;
        window.ResolveCommand(ShellCommand.DecreaseFontSize).Execute(null);
        Assert.Equal(EditorFontSize.Min, window.HexView.FontSize);
    });
}
