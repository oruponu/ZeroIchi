using Avalonia.Controls;
using Avalonia.Threading;
using ZeroIchi.Views;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class DialogAppearanceTests
{
    [Fact]
    public Task Linux_AddsLinuxStylesAndKeepsTheDefaultButtonAccent() => HeadlessTestApp.RunAsync(() =>
    {
        var defaultButton = new Button { IsDefault = true, Classes = { "accent" } };
        var otherButton = new Button();
        var dialog = new Window { Content = new StackPanel { Children = { defaultButton, otherButton } } };

        DialogAppearance.Attach(dialog, isMacOS: false, isLinux: true);
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        otherButton.Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Single(dialog.Styles.OfType<LinuxStyles>());
        Assert.Empty(dialog.Styles.OfType<MacStyles>());
        Assert.DoesNotContain("accent", defaultButton.Classes);

        dialog.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task Windows_AddsNoPlatformStyles() => HeadlessTestApp.RunAsync(() =>
    {
        var dialog = new Window { Content = new StackPanel() };

        DialogAppearance.Attach(dialog, isMacOS: false, isLinux: false);

        Assert.Empty(dialog.Styles.OfType<LinuxStyles>());
        Assert.Empty(dialog.Styles.OfType<MacStyles>());
        return Task.CompletedTask;
    });
}
