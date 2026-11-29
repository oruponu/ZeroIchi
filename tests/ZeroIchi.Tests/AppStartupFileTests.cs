namespace ZeroIchi.Tests;

public sealed class AppStartupFileTests
{
    [Fact]
    public void GetStartupFilePath_NoArguments_ReturnsNull()
    {
        Assert.Null(App.GetStartupFilePath([]));
    }

    [Fact]
    public void GetStartupFilePath_NullArguments_ReturnsNull()
    {
        Assert.Null(App.GetStartupFilePath(null));
    }

    [Fact]
    public void GetStartupFilePath_RelativePath_ResolvesAgainstTheCurrentDirectory()
    {
        Assert.Equal(Path.Combine(Environment.CurrentDirectory, "data.bin"), App.GetStartupFilePath(["data.bin"]));
    }

    [Fact]
    public void GetStartupFilePath_SeveralPaths_UsesTheFirst()
    {
        var first = Path.Combine(Path.GetTempPath(), "first.bin");
        var second = Path.Combine(Path.GetTempPath(), "second.bin");

        Assert.Equal(first, App.GetStartupFilePath([first, second]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void GetStartupFilePath_BlankArgument_ReturnsNull(string argument)
    {
        Assert.Null(App.GetStartupFilePath([argument]));
    }
}
