using ZeroIchi.Models;

namespace ZeroIchi.Tests.Models;

public class EditorFontSizeTests
{
    [Theory]
    [InlineData(null, 13)]
    [InlineData(0.0, 13)]
    [InlineData(7.0, 13)]
    [InlineData(33.0, 13)]
    [InlineData(-20.0, 13)]
    [InlineData(double.NaN, 13)]
    [InlineData(8.0, 8)]
    [InlineData(20.0, 20)]
    [InlineData(32.0, 32)]
    [InlineData(19.6, 20)]
    [InlineData(31.5, 32)]
    public void Normalize_IsAWholeSizeInRangeOrTheDefault(double? value, double expected) =>
        Assert.Equal(expected, EditorFontSize.Normalize(value));

    [Theory]
    [InlineData(13, 1, 14)]
    [InlineData(13, -1, 12)]
    [InlineData(31, 3, 32)]
    [InlineData(32, 1, 32)]
    [InlineData(8, -1, 8)]
    public void Change_StaysInRange(double current, int steps, double expected) =>
        Assert.Equal(expected, EditorFontSize.Change(current, steps));
}
