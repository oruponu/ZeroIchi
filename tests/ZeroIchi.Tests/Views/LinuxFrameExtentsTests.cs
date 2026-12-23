using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class LinuxFrameExtentsTests
{
    private static readonly FrameExtents Shadow = new(10, 10, 10, 10);

    [Theory]
    [InlineData(1, 1, 3, 2, 4)]
    [InlineData(1.5, 2, 4, 3, 6)]
    [InlineData(2, 2, 6, 4, 8)]
    public void FromShadow_ReturnsDevicePixels(double scaling, int left, int right, int top, int bottom) =>
        Assert.Equal(new FrameExtents(left, right, top, bottom), FrameExtents.FromShadow(new Thickness(1, 2, 3, 4), scaling));

    [Fact]
    public Task Attach_PublishesTheShadowOfTheTheme() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true);
        var published = Record(window);

        var shadow = MainWindowLinuxTests.CreateDecorations(window).ShadowThickness;
        Assert.Equal([FrameExtents.FromShadow(shadow, 1)], published);
        Assert.Equal([Shadow], published);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(WindowState.Maximized)]
    [InlineData(WindowState.FullScreen)]
    public Task StateWithoutShadow_PublishesZeroUntilRestored(WindowState state) => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true) { DataContext = CreateViewModel() };
        var published = Record(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.WindowState = state;
        Assert.Equal([Shadow, default], published);

        window.WindowState = WindowState.Normal;
        Assert.Equal([Shadow, default, Shadow], published);
        await HeadlessTestApp.CloseAsync(window);
    });

    [Theory]
    [InlineData(WindowState.Maximized)]
    [InlineData(WindowState.FullScreen)]
    public Task Minimizing_KeepsTheExtentsOfTheStateBefore(WindowState state) => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true) { DataContext = CreateViewModel() };
        var published = Record(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.WindowState = state;
        window.WindowState = WindowState.Minimized;
        window.WindowState = state;

        Assert.Equal([Shadow, default], published);
        await HeadlessTestApp.CloseAsync(window);
    });

    [Fact]
    public Task ScalingChange_PublishesTheScaledShadow() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true) { DataContext = CreateViewModel() };
        var published = Record(window);
        window.Show();

        window.SetRenderScaling(1.5);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([Shadow, new FrameExtents(15, 15, 15, 15)], published);
        await HeadlessTestApp.CloseAsync(window);
    });

    private static List<FrameExtents> Record(Window window)
    {
        var published = new List<FrameExtents>();
        LinuxFrameExtents.Attach(window, published.Add);
        return published;
    }
}
