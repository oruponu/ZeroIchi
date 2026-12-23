using Avalonia.Media;
using System.Globalization;

namespace ZeroIchi.Tests;

[Collection(HeadlessTestApp.Collection)]
public sealed class AppFontFallbackTests
{
    private static readonly CultureInfo Japanese = CultureInfo.GetCultureInfo("ja");
    private static readonly CultureInfo JapaneseJapan = CultureInfo.GetCultureInfo("ja-JP");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
    private static readonly CultureInfo EnglishUnitedStates = CultureInfo.GetCultureInfo("en-US");

    [Fact]
    public void SelectFontFallbackCulture_JapaneseOnAnEnglishSystem_UsesJapanese()
    {
        Assert.Equal("ja", App.SelectFontFallbackCulture(Japanese, EnglishUnitedStates).Name);
    }

    [Fact]
    public void SelectFontFallbackCulture_EnglishOnAJapaneseSystem_UsesTheSystem()
    {
        Assert.Equal("ja-JP", App.SelectFontFallbackCulture(English, JapaneseJapan).Name);
    }

    [Fact]
    public void SelectFontFallbackCulture_EnglishOnAnEnglishSystem_UsesTheSystem()
    {
        Assert.Equal("en-US", App.SelectFontFallbackCulture(English, EnglishUnitedStates).Name);
    }

    [Fact]
    public void SelectTextColumnFallbacks_DropsTheUiFontAndDuplicates()
    {
        var names = App.SelectTextColumnFallbacks(".AppleSystemUIFont",
            [".AppleSystemUIFont", "Hiragino Sans", "Hiragino Sans", "PingFang TC"]);

        Assert.Equal(["Hiragino Sans", "PingFang TC"], names);
    }

    [Theory]
    [InlineData("Inter SemiBold", FontWeight.SemiBold)]
    [InlineData("Inter", FontWeight.Normal)]
    public Task GetFamilyName_ReturnsTheFamilyWithEveryWeight(string familyName, FontWeight weight) => HeadlessTestApp.RunAsync(() =>
    {
        var typeface = new Typeface(new FontFamily($"avares://Avalonia.Fonts.Inter/Assets#{familyName}"), FontStyle.Normal, weight);

        Assert.Equal("Inter", App.GetFamilyName(typeface));
        return Task.CompletedTask;
    });
}
