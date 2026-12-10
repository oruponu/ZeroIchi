using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using ZeroIchi.Localization;
using ZeroIchi.Models.Text;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowTextEncodingMenuTests
{
    private static MenuItem TextEncodingMenu(MainWindow window) =>
        window.GetLogicalDescendants().OfType<MenuItem>()
            .Single(item => Equals(item.Header, Strings.MenuViewTextEncoding));

    private static MenuItem ItemOf(MenuItem menu, string header) =>
        menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, header));

    [Fact]
    public Task ViewMenu_HasTextEncodingSubmenuWithAsciiAndUtf8() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false) { DataContext = CreateViewModel() };

        var menu = TextEncodingMenu(window);
        var view = Assert.IsType<MenuItem>(menu.Parent);

        Assert.Same(menu, view.Items.OfType<MenuItem>().Last());
        Assert.Equal(["ASCII", "UTF-8"], menu.Items.OfType<MenuItem>().Select(item => item.Header));
        Assert.All(menu.Items.OfType<MenuItem>(), item => Assert.Equal(MenuItemToggleType.Radio, item.ToggleType));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TextEncodingItems_FollowTheViewModel() => HeadlessTestApp.RunAsync(() =>
    {
        var vm = CreateViewModel();
        var window = new MainWindow(isMacOS: false) { DataContext = vm };
        var menu = TextEncodingMenu(window);
        var ascii = ItemOf(menu, "ASCII");
        var utf8 = ItemOf(menu, "UTF-8");
        Dispatcher.UIThread.RunJobs();

        Assert.True(ascii.IsChecked);
        Assert.False(utf8.IsChecked);

        utf8.Command!.Execute(utf8.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(TextColumnEncoding.Utf8, vm.TextEncoding);
        Assert.False(ascii.IsChecked);
        Assert.True(utf8.IsChecked);
        return Task.CompletedTask;
    });
}
