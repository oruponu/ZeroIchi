using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZeroIchi.Controls;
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

    [Fact]
    public Task ViewMenu_HasTextEncodingSubmenu() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false) { DataContext = CreateViewModel() };

        var menu = TextEncodingMenu(window);
        var view = Assert.IsType<MenuItem>(menu.Parent);

        var items = menu.Items.OfType<MenuItem>().ToList();

        Assert.Same(menu, view.Items.OfType<MenuItem>().Last());
        Assert.Equal(["ASCII", "UTF-8", "Shift__JIS", "UTF-16 LE", "UTF-16 BE", Strings.MenuViewUtf16Shift],
            items.Select(item => item.Header));
        Assert.All(items[..^1], item => Assert.Equal(MenuItemToggleType.Radio, item.ToggleType));
        Assert.Equal(MenuItemToggleType.CheckBox, items[^1].ToggleType);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TextEncodingItems_FollowTheViewModel() => HeadlessTestApp.RunAsync(() =>
    {
        var vm = CreateViewModel();
        var window = new MainWindow(isMacOS: false) { DataContext = vm };
        var items = TextEncodingMenu(window).Items.OfType<MenuItem>().SkipLast(1).ToList();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([true, false, false, false, false], items.Select(item => item.IsChecked));

        foreach (var encoding in (TextColumnEncoding[])[TextColumnEncoding.Utf8, TextColumnEncoding.ShiftJis,
            TextColumnEncoding.Utf16Le, TextColumnEncoding.Utf16Be, TextColumnEncoding.Ascii])
        {
            var item = items[(int)encoding];
            item.Command!.Execute(item.CommandParameter);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(encoding, vm.TextEncoding);
            Assert.Equal([item], items.Where(i => i.IsChecked));
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task Utf16ShiftItem_FollowsTheViewModel() => HeadlessTestApp.RunAsync(async () =>
    {
        var vm = CreateViewModel();
        var window = new MainWindow(isMacOS: false) { DataContext = vm };
        var item = TextEncodingMenu(window).Items.OfType<MenuItem>().Last();
        Dispatcher.UIThread.RunJobs();
        Assert.Same(vm.ToggleUtf16ShiftCommand, item.Command);
        Assert.False(item.Command!.CanExecute(item.CommandParameter));

        await vm.SetTextEncodingCommand.ExecuteAsync(TextColumnEncoding.Utf16Le);
        Assert.True(item.Command.CanExecute(item.CommandParameter));
        Assert.False(item.IsChecked);

        item.Command.Execute(item.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        Assert.True(item.IsChecked);
    });

    [Fact]
    public Task SearchMode_ShowsTheEncodingNameWithItsUnderscore() => HeadlessTestApp.RunAsync(async () =>
    {
        var vm = CreateViewModel();
        var window = new MainWindow { DataContext = vm };
        window.Show();
        vm.OpenSearchCommand.Execute(null);
        try
        {
            foreach (var (encoding, name) in ((TextColumnEncoding, string)[])[
                (TextColumnEncoding.Ascii, "UTF-8"), (TextColumnEncoding.Utf8, "UTF-8"),
                (TextColumnEncoding.ShiftJis, "Shift_JIS"), (TextColumnEncoding.Utf16Le, "UTF-16 LE"),
                (TextColumnEncoding.Utf16Be, "UTF-16 BE")])
            {
                await vm.SetTextEncodingCommand.ExecuteAsync(encoding);
                Dispatcher.UIThread.RunJobs();

                var button = window.SearchBar.GetVisualDescendants().OfType<ModeToggleButton>().Last();
                var text = Assert.Single(button.GetVisualDescendants().OfType<TextBlock>());
                Assert.IsNotType<AccessText>(text);
                Assert.Equal(name, text.Text);
            }
        }
        finally { await HeadlessTestApp.CloseAsync(window); }
    });
}
