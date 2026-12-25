using Avalonia.Controls;
using ZeroIchi.Infrastructure;

namespace ZeroIchi.Tests.Infrastructure;

[Collection(HeadlessTestApp.Collection)]
public sealed class AvaloniaClipboardServiceTests
{
    [Fact]
    public Task SetText_ReplacesTheCopiedBytes() => HeadlessTestApp.RunAsync(async () =>
    {
        var clipboard = new AvaloniaClipboardService(new Window());
        await clipboard.SetBytesAsync([0x57], "57");

        await clipboard.SetTextAsync("44100");

        Assert.Equal("44100", await clipboard.GetTextAsync());
        Assert.Null(await clipboard.TryGetBytesAsync());
    });
}
