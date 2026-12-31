using Avalonia.Headless;
using static ZeroIchi.Tests.HeadlessTestApp;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlScrollBarTests : HexViewScrollTest
{
    [Fact]
    public Task WideningTheWindow_GivesTheSpaceOfTheHorizontalBarBack() => RunAsync(16, editor =>
    {
        var viewport = editor.Viewport;

        editor.Window.Width = 1000;
        RunLayout();
        Assert.True(editor.Viewport.Height < viewport.Height);

        editor.Window.Width = 1400;
        RunLayout();
        Assert.Equal(viewport, editor.Viewport);
        Assert.Equal(viewport, editor.View.Bounds.Size);
    });

    [Fact]
    public Task HeighteningTheWindow_GivesTheSpaceOfTheVerticalBarBack() => RunAsync(16, editor =>
    {
        var width = editor.Viewport.Width;

        editor.Window.Height = editor.Extent.Height + 1000;
        RunLayout();

        Assert.Equal(width + 12, editor.Viewport.Width);
    });

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 1.25)]
    [InlineData(false, 1.5)]
    [InlineData(false, 1.75)]
    [InlineData(false, 2)]
    [InlineData(false, 2.25)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public Task DefaultWindowWidth_FitsSixteenBytesPerLine(bool isMacOS, double scaling) => RunAsync(16, editor =>
    {
        editor.Window.SetRenderScaling(scaling);
        RunLayout();

        Assert.Equal(0, editor.MaxOffsetX);
    }, width: 1280, isMacOS: isMacOS);
}
