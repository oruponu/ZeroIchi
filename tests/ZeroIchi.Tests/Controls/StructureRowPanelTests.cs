using ZeroIchi.Controls;

namespace ZeroIchi.Tests.Controls;

public sealed class StructureRowPanelTests
{
    [Theory]
    [InlineData(200, 50, 60, 40, 50, 60, 40)]
    [InlineData(120, 50, 60, 40, 50, 30, 40)]
    [InlineData(150, 80, 60, 200, 80, 0, 70)]
    [InlineData(100, 80, 0, 200, 52, 0, 48)]
    [InlineData(80, 50, 60, 40, 40, 0, 40)]
    [InlineData(30, 50, 0, 60, 15, 0, 15)]
    [InlineData(0, 50, 60, 40, 0, 0, 0)]
    [InlineData(-5, 50, 60, 40, 0, 0, 0)]
    public void Fit_ShrinksTheDetailFirst(double available, double name, double detail, double value,
        double expectedName, double expectedDetail, double expectedValue)
    {
        Assert.Equal((expectedName, expectedDetail, expectedValue), StructureRowPanel.Fit(available, name, detail, value));
    }
}
