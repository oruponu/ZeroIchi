using ZeroIchi.Views;

namespace ZeroIchi.Tests.Views;

public sealed class MacMenuTextTests
{
    [Theory]
    [InlineData("ファイル(_F)", "ファイル")]
    [InlineData("開く(_O)...", "開く…")]
    [InlineData("_File", "File")]
    [InlineData("E_xit", "Exit")]
    [InlineData("Save _As...", "Save As…")]
    [InlineData("Se_ttings...", "Settings…")]
    [InlineData("a__b", "a_b")]
    [InlineData("ファイル（_F）", "ファイル（F）")]
    [InlineData("a...b", "a...b")]
    public void FromAccessKeyText_RemovesAccessKeyAndUsesEllipsis(string input, string expected)
    {
        Assert.Equal(expected, MacMenuText.FromAccessKeyText(input));
    }
}
