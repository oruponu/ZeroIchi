using Avalonia.Controls;
using Avalonia.LogicalTree;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowFontSizeMenuTests
{
    private static List<MenuItem> ViewSubmenus(MainWindow window) =>
        [.. window.GetLogicalDescendants().OfType<MenuItem>()
            .Single(item => item.Header as string == "表示(_V)")
            .Items.OfType<MenuItem>().Where(item => item.ItemCount > 0)];

    [Fact]
    public Task ViewMenu_HasFontSizeSubmenuAboveBytesPerLine() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false) { DataContext = CreateViewModel() };

        var submenus = ViewSubmenus(window);

        Assert.Equal(["フォントサイズ(_F)", "1 行のバイト数(_B)", "文字コード(_E)"], submenus.Select(item => item.Header));
        var items = submenus[0].Items.OfType<MenuItem>().ToList();
        Assert.Equal(["拡大(_I)", "縮小(_D)", "リセット(_R)"], items.Select(item => item.Header));
        Assert.Equal(
            new[] { ShellCommand.IncreaseFontSize, ShellCommand.DecreaseFontSize, ShellCommand.ResetFontSize }
                .Select(command => ShortcutMap.Primary(command, isMacOS: false)),
            items.Select(item => item.InputGesture));
        return Task.CompletedTask;
    });

    [Fact]
    public Task FontSizeItems_ChangeTheHexView() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false) { DataContext = CreateViewModel() };
        var items = ViewSubmenus(window)[0].Items.OfType<MenuItem>().ToList();
        window.HexView.FontSize = 20;

        items[0].Command!.Execute(null);
        Assert.Equal(21, window.HexView.FontSize);
        items[1].Command!.Execute(null);
        Assert.Equal(20, window.HexView.FontSize);
        items[2].Command!.Execute(null);
        Assert.Equal(13, window.HexView.FontSize);
        return Task.CompletedTask;
    });
}
