using Avalonia;
using ZeroIchi.Models;
using ZeroIchi.Views;

namespace ZeroIchi.Tests.Views;

public sealed class WindowPlacementFitterTests
{
    private static readonly ScreenArea Primary = new(new PixelRect(0, 0, 1920, 1040), 1.0, IsPrimary: true);

    private static WindowPlacement At(int x, int y, double width = 800, double height = 600) =>
        new(x, y, width, height, IsMaximized: false);

    [Fact]
    public void PlacementInsideAScreen_IsKept()
    {
        var fitted = WindowPlacementFitter.Fit(At(100, 50), [Primary]);

        Assert.Equal(new FittedPlacement(new PixelPoint(100, 50), 800, 600), fitted);
    }

    [Fact]
    public void PlacementOnAScreenThatIsGone_DropsThePosition()
    {
        var fitted = WindowPlacementFitter.Fit(At(-1800, 100), [Primary]);

        Assert.Equal(new FittedPlacement(null, 800, 600), fitted);
    }

    [Fact]
    public void TitleBarAboveTheScreen_DropsThePosition()
    {
        Assert.Null(WindowPlacementFitter.Fit(At(100, -100), [Primary]).Position);
    }

    [Fact]
    public void OnlyASliverOfTheTitleBarOnTheScreen_DropsThePosition()
    {
        Assert.Null(WindowPlacementFitter.Fit(At(1880, 100), [Primary]).Position);
    }

    [Fact]
    public void WindowPartlyOffTheLeftEdge_IsKept()
    {
        Assert.Equal(new PixelPoint(-500, 100), WindowPlacementFitter.Fit(At(-500, 100), [Primary]).Position);
    }

    [Fact]
    public void SizeLargerThanTheWorkingArea_IsShrunkInDeviceIndependentPixels()
    {
        var hiDpi = new ScreenArea(new PixelRect(0, 0, 2880, 1740), 1.5, IsPrimary: true);

        var fitted = WindowPlacementFitter.Fit(At(0, 0, 2400, 1500), [hiDpi]);

        Assert.Equal(new FittedPlacement(new PixelPoint(0, 0), 1920, 1160), fitted);
    }

    [Fact]
    public void PlacementOnASecondaryScreen_UsesThatScreensScaling()
    {
        var secondary = new ScreenArea(new PixelRect(1920, 0, 3840, 2120), 2.0, IsPrimary: false);

        var fitted = WindowPlacementFitter.Fit(At(2000, 100, 2000, 1200), [Primary, secondary]);

        Assert.Equal(new FittedPlacement(new PixelPoint(2000, 100), 1920, 1060), fitted);
    }

    [Fact]
    public void DroppedPosition_ShrinksTheSizeToThePrimaryScreen()
    {
        var secondary = new ScreenArea(new PixelRect(-1280, 0, 1280, 1000), 1.0, IsPrimary: false);

        var fitted = WindowPlacementFitter.Fit(At(5000, 100, 2000, 1200), [secondary, Primary]);

        Assert.Equal(new FittedPlacement(null, 1920, 1040), fitted);
    }

    [Fact]
    public void NoScreens_KeepsThePlacement()
    {
        Assert.Equal(new FittedPlacement(new PixelPoint(-1800, 100), 800, 600), WindowPlacementFitter.Fit(At(-1800, 100), []));
    }
}
