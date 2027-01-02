using Avalonia.Controls.Documents;
using Avalonia.Media;
using ZeroIchi.Controls;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class MatchTextBlockTests
{
    private static string TextOf(MatchTextBlock block) => string.Concat(block.Inlines!.Cast<Run>().Select(run => run.Text));

    [Fact]
    public Task Text_IsJoinedWithoutSpaces() => HeadlessTestApp.RunAsync(() =>
    {
        var block = new MatchTextBlock { Before = "a", Match = "b", After = "c" };

        Assert.Equal("\u202Dabc", TextOf(block));
        var colored = Assert.Single(block.Inlines!, inline => inline.IsSet(TextElement.ForegroundProperty));
        Assert.Equal("b", Assert.IsType<Run>(colored).Text);
        Assert.Equal(Color.Parse("#FFE090"), Assert.IsAssignableFrom<ISolidColorBrush>(colored.Foreground).Color);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ChangingAProperty_UpdatesTheText() => HeadlessTestApp.RunAsync(() =>
    {
        var block = new MatchTextBlock { Before = "a", Match = "b", After = "c" };

        block.Before = "";
        block.Match = "x";
        block.After = "yz";

        Assert.Equal("\u202Dxyz", TextOf(block));
        return Task.CompletedTask;
    });
}
