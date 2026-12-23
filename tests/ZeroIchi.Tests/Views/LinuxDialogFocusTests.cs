using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class LinuxDialogFocusTests
{
    [Fact]
    public Task KeysGoToTheDialogAndNeverToTheOwner() => RunAsync(async (owner, input) =>
    {
        var ownerEvents = CountKeyEvents(owner);
        var dialog = CreateDialog();
        var closed = dialog.ShowDialog(owner);

        Press(dialog, Key.A, PhysicalKey.A);
        dialog.KeyTextInput("a");
        Assert.Equal(0, ownerEvents());
        Assert.True(string.IsNullOrEmpty(input.Text));

        Press(dialog, Key.Escape, PhysicalKey.Escape);
        await HeadlessTestApp.WaitUntilAsync(() => closed.IsCompleted);
        Assert.Equal(0, ownerEvents());
    });

    [Fact]
    public Task Closing_GivesTheFocusBackToTheOwner() => RunAsync(async (owner, input) =>
    {
        var dialog = CreateDialog();
        IInputElement? focusedWhenClosed = null;
        dialog.Closed += (_, _) => focusedWhenClosed = owner.FocusManager.GetFocusedElement();
        _ = dialog.ShowDialog(owner);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(owner.FocusManager.GetFocusedElement());

        await HeadlessTestApp.CloseAsync(dialog);

        Assert.Same(input, focusedWhenClosed);
        owner.KeyTextInput("a");
        Assert.Equal("a", input.Text);
    });

    [Theory]
    [InlineData(typeof(AboutDialog), "RepositoryLink")]
    [InlineData(typeof(ErrorDialog), "OkButton")]
    [InlineData(typeof(LicensesDialog), "CloseButton")]
    [InlineData(typeof(SaveChangesDialog), "SaveButton")]
    [InlineData(typeof(SettingsDialog), "LanguageComboBox")]
    public Task EveryDialog_HandlesTabReturnAndEscape(Type dialogType, string firstTabStop) => RunAsync(async (owner, input) =>
    {
        var ownerEvents = CountKeyEvents(owner);

        var dialog = CreateDialog(dialogType);
        var closed = dialog.ShowDialog(owner);
        Press(dialog, Key.Tab, PhysicalKey.Tab);
        var focused = Assert.IsAssignableFrom<Visual>(dialog.FocusManager.GetFocusedElement());
        Assert.Contains(focused.GetSelfAndVisualAncestors(), visual => (visual as Control)?.Name == firstTabStop);
        Press(dialog, Key.Escape, PhysicalKey.Escape);
        await HeadlessTestApp.WaitUntilAsync(() => closed.IsCompleted);

        dialog = CreateDialog(dialogType);
        closed = dialog.ShowDialog(owner);
        Press(dialog, Key.Return, PhysicalKey.Enter);
        await HeadlessTestApp.WaitUntilAsync(() => closed.IsCompleted);

        Assert.Equal(0, ownerEvents());
    });

    [Fact]
    public Task DefaultButton_LosesItsAccentWhileAnotherButtonIsFocused() => RunAsync(async (owner, input) =>
    {
        var dialog = new SaveChangesDialog(isMacOS: false, isLinux: true);
        _ = dialog.ShowDialog(owner);

        Press(dialog, Key.Tab, PhysicalKey.Tab);
        Assert.Contains("accent", dialog.SaveButton.Classes);
        Press(dialog, Key.Tab, PhysicalKey.Tab);
        Assert.DoesNotContain("accent", dialog.SaveButton.Classes);

        await HeadlessTestApp.CloseAsync(dialog);
    });

    [Fact]
    public Task NestedDialog_TakesTheKeysAndGivesTheFocusBack() => RunAsync(async (owner, input) =>
    {
        var about = (AboutDialog)CreateDialog(typeof(AboutDialog));
        _ = about.ShowDialog(owner);
        Dispatcher.UIThread.RunJobs();
        about.LicensesButton.Focus();
        var aboutEvents = CountKeyEvents(about);

        var licenses = CreateDialog(typeof(LicensesDialog));
        var closed = licenses.ShowDialog(about);
        Press(licenses, Key.Escape, PhysicalKey.Escape);
        await HeadlessTestApp.WaitUntilAsync(() => closed.IsCompleted);

        Assert.Equal(0, aboutEvents());
        Assert.True(about.IsVisible);
        Assert.True(about.LicensesButton.IsFocused);
        await HeadlessTestApp.CloseAsync(about);
        Assert.True(input.IsFocused);
    });

    [Fact]
    public Task DialogOpenedFromTheMenu_TakesTheFocusAndGivesItBackToTheHexView() => WithThemeAsync(async () =>
    {
        var window = new MainWindow(isMacOS: false, isLinux: true) { DataContext = CreateViewModel(), Width = 900, Height = 500 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.HexView.IsFocused);
        var dialog = CreateDialog();
        var item = new MenuItem();
        item.Click += (_, _) => _ = dialog.ShowDialog(window);
        window.FileMenu.Items.Add(item);

        window.MainMenu.Open();
        window.FileMenu.Open();
        Dispatcher.UIThread.RunJobs();
        item.Focus();
        Press(window, Key.Return, PhysicalKey.Enter);

        Assert.True(dialog.IsVisible);
        Assert.False(window.MainMenu.IsOpen);
        Assert.Null(window.FocusManager.GetFocusedElement());

        await HeadlessTestApp.CloseAsync(dialog);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.HexView.IsFocused);
        await HeadlessTestApp.CloseAsync(window);
    });

    private static Task RunAsync(Func<Window, TextBox, Task> test) => WithThemeAsync(async () =>
    {
        var input = new TextBox();
        var owner = new Window { Content = input };
        owner.Show();
        input.Focus();
        Dispatcher.UIThread.RunJobs();
        try
        {
            await test(owner, input);
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(owner);
        }
    });

    private static Task WithThemeAsync(Func<Task> test) => HeadlessTestApp.RunAsync(async () =>
    {
        var theme = new FluentTheme();
        Application.Current!.Styles.Add(theme);
        try
        {
            await test();
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
        }
    });

    private static Window CreateDialog()
    {
        var dialog = new Window { Content = new StackPanel { Children = { new Button(), new Button { IsDefault = true } } } };
        DialogAppearance.Attach(dialog, isMacOS: false, isLinux: true);
        dialog.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                dialog.Close();
        };
        return dialog;
    }

    // The constructors pick the behaviour of the system that runs the tests
    private static Window CreateDialog(Type dialogType)
    {
        var dialog = (Window)Activator.CreateInstance(dialogType)!;
        if (!OperatingSystem.IsLinux())
            LinuxDialogFocus.Attach(dialog);
        return dialog;
    }

    private static Func<int> CountKeyEvents(Window window)
    {
        var count = 0;
        window.AddHandler(InputElement.KeyDownEvent, (_, _) => count++, RoutingStrategies.Tunnel);
        window.AddHandler(InputElement.TextInputEvent, (_, _) => count++, RoutingStrategies.Tunnel);
        return () => count;
    }

    private static void Press(Window window, Key key, PhysicalKey physicalKey) =>
        window.KeyPress(key, RawInputModifiers.None, physicalKey, null);
}
