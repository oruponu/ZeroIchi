using ZeroIchi.Controls;

namespace ZeroIchi.Tests.Controls;

public sealed class StructureGuidesTests
{
    [Theory]
    [InlineData(0, 240, 0)]
    [InlineData(4, 240, 64)]
    [InlineData(5, 240, 70)]
    [InlineData(13, 240, 118)]
    [InlineData(40, 240, 120)]
    [InlineData(3, 140, 48)]
    [InlineData(12, 140, 70)]
    [InlineData(5, double.PositiveInfinity, 70)]
    public void Indent_IsNarrowInDeepRows(int depth, double available, double expected)
    {
        Assert.Equal(expected, StructureGuides.Indent(depth, available));
    }
}
