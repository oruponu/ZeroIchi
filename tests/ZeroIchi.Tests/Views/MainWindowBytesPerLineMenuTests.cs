using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowBytesPerLineMenuTests
{
    private static MenuItem MenuOf(MainWindow window, string header) =>
        window.GetLogicalDescendants().OfType<MenuItem>().Single(item => Equals(item.Header, header));

    private static MenuItem[] ItemsOf(MenuItem menu) => [.. menu.Items.OfType<MenuItem>()];

    [Fact]
    public Task ViewMenu_HasBytesPerLineSubmenuAboveTextEncoding() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false) { DataContext = CreateViewModel() };

        var menu = MenuOf(window, Strings.MenuViewBytesPerLine);
        var view = Assert.IsType<MenuItem>(menu.Parent);

        Assert.Equal(view.Items.IndexOf(MenuOf(window, Strings.MenuViewTextEncoding)) - 1, view.Items.IndexOf(menu));
        Assert.Equal(["8", "16", "32"], ItemsOf(menu).Select(item => item.Header));
        Assert.All(ItemsOf(menu), item => Assert.Equal(MenuItemToggleType.Radio, item.ToggleType));
        return Task.CompletedTask;
    });

    [Fact]
    public Task BytesPerLineItems_ChangeTheHexView() => HeadlessTestApp.RunAsync(() =>
    {
        var vm = CreateViewModel();
        var window = new MainWindow(isMacOS: false) { DataContext = vm };
        var items = ItemsOf(MenuOf(window, Strings.MenuViewBytesPerLine));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([false, true, false], items.Select(item => item.IsChecked));

        foreach (var (index, expected) in new[] { (2, 32), (0, 8), (1, 16) })
        {
            items[index].Command!.Execute(items[index].CommandParameter);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(expected, vm.BytesPerLine);
            Assert.Equal(expected, window.HexView.BytesPerLine);
            Assert.Equal(Enumerable.Range(0, 3).Select(i => i == index), items.Select(item => item.IsChecked));
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task SavedBytesPerLine_IsAppliedAtStartup() => HeadlessTestApp.RunAsync(() =>
    {
        var vm = CreateViewModel(settings: CreateSettings(new AppSettings { BytesPerLine = 8 }));
        var window = new MainWindow(isMacOS: false) { DataContext = vm };
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(8, window.HexView.BytesPerLine);
        return Task.CompletedTask;
    });
}
