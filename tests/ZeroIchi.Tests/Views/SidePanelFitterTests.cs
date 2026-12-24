using ZeroIchi.Views;

namespace ZeroIchi.Tests.Views;

public sealed class SidePanelFitterTests
{
    [Theory]
    [InlineData(1268, 260.0, 240.0, 260, 240)]
    [InlineData(712, 260.0, 240.0, 260, 240)]
    [InlineData(648, 260.0, 240.0, 196, 240)]
    [InlineData(588, 260.0, 240.0, 160, 216)]
    [InlineData(528, 260.0, 240.0, 160, 160)]
    [InlineData(528, 159.5, 240.0, 159.5, 160)]
    [InlineData(428, null, 240.0, 0, 222)]
    [InlineData(400, 260.0, null, 194, 0)]
    [InlineData(388, null, null, 0, 0)]
    [InlineData(double.PositiveInfinity, 5000.0, 240.0, 5000, 240)]
    public void Fit_ReturnsTheWidthsToShow(double available, double? structure, double? inspector,
        double expectedStructure, double expectedInspector)
    {
        Assert.Equal(new SidePanelWidths(expectedStructure, expectedInspector),
            SidePanelFitter.Fit(available, structure, inspector));
    }
}
