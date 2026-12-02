using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowMacOSTests
{
    [Fact]
    public Task MacOS_HidesInWindowMenuAndCaptionButtons() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: true) { DataContext = CreateViewModel() };

        Assert.False(window.FindControl<Menu>("MainMenu")!.IsVisible);
        Assert.False(window.FindControl<StackPanel>("CaptionButtons")!.IsVisible);
        Assert.NotNull(NativeMenu.GetMenu(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task MacOS_UsesSolidBackground() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: true);

        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(window.Background);
        Assert.Equal(Color.Parse("#FF202020"), brush.Color);
        Assert.Equal([WindowTransparencyLevel.None], window.TransparencyLevelHint);
        return Task.CompletedTask;
    });

    [Fact]
    public Task MacOS_RebuildsTheMenuWhenTheViewModelChanges() => HeadlessTestApp.RunAsync(() =>
    {
        var first = CreateViewModel();
        var second = CreateViewModel();
        var window = new MainWindow(isMacOS: true) { DataContext = first };
        var firstMenu = NativeMenu.GetMenu(window);

        window.DataContext = second;

        var secondMenu = NativeMenu.GetMenu(window);
        Assert.NotNull(secondMenu);
        Assert.NotSame(firstMenu, secondMenu);
        var newFile = secondMenu.Items.OfType<NativeMenuItem>().First().Menu!.Items.OfType<NativeMenuItem>().First();
        Assert.Same(second.NewFileCommand, newFile.Command);

        window.DataContext = null;

        Assert.Null(NativeMenu.GetMenu(window));
        return Task.CompletedTask;
    });

    // After a dialog closes, macOS shows a stale menu bar until its items are exported anew
    [Fact]
    public Task MacOS_ActivatingTheWindow_ReplacesTheMenuBarItemsOnceThePlatformIsDone() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow(isMacOS: true) { DataContext = CreateViewModel() };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var menu = NativeMenu.GetMenu(window)!;
        var before = menu.Items.ToList();
        var entries = before.Select(item => ((NativeMenuItem)item).Menu!.Items.ToList()).ToList();

        window.Activate();
        var duringActivation = menu.Items.ToList();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(before, duringActivation);
        Assert.Same(menu, NativeMenu.GetMenu(window));
        var after = menu.Items.OfType<NativeMenuItem>().ToList();
        Assert.All(before.Zip(after), pair => Assert.NotSame(pair.First, pair.Second));
        Assert.Equal(["ファイル", "編集", "表示", "ウインドウ"], after.Select(item => item.Header));
        Assert.Equal(entries, after.Select(item => item.Menu!.Items.ToList()));
        await HeadlessTestApp.CloseAsync(window);
    });

    [Fact]
    public Task Windows_KeepsInWindowMenuAndMica() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false) { DataContext = CreateViewModel() };

        Assert.True(window.FindControl<Menu>("MainMenu")!.IsVisible);
        Assert.True(window.FindControl<StackPanel>("CaptionButtons")!.IsVisible);
        Assert.Null(NativeMenu.GetMenu(window));
        Assert.Contains(WindowTransparencyLevel.Mica, window.TransparencyLevelHint);
        return Task.CompletedTask;
    });
}
