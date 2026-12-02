using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using ZeroIchi.Views;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class EditCommandRouterTests
{
    private sealed record TestWindow(Window Window, TextBox TextBox, Button Button)
    {
        public object? FocusedElement()
        {
            Dispatcher.UIThread.RunJobs();
            return Window.FocusManager?.GetFocusedElement();
        }
    }

    private static TestWindow ShowWindow()
    {
        var textBox = new TextBox { Text = "hello world" };
        var button = new Button { Content = "x" };
        var window = new Window { Content = new StackPanel { Children = { textBox, button } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new TestWindow(window, textBox, button);
    }

    private static void Focus(TestWindow test, Avalonia.Input.InputElement element)
    {
        element.Focus();
        Assert.Same(element, test.FocusedElement());
    }

    [Fact]
    public Task TextBoxFocused_ExecutesTextBoxAction() => HeadlessTestApp.RunAsync(async () =>
    {
        var test = ShowWindow();
        try
        {
            var documentExecuted = false;
            TextBox? target = null;
            var router = new EditCommandRouter(
                () => new RelayCommand(() => documentExecuted = true), null, tb => target = tb, test.FocusedElement);
            Focus(test, test.TextBox);

            router.Execute(null);

            Assert.Same(test.TextBox, target);
            Assert.False(documentExecuted);
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(test.Window);
        }
    });

    [Fact]
    public Task TextBoxFocused_CanExecuteEvenIfDocumentCommandCannot() => HeadlessTestApp.RunAsync(async () =>
    {
        var test = ShowWindow();
        try
        {
            var router = new EditCommandRouter(
                () => new RelayCommand(() => { }, () => false), null, _ => { }, test.FocusedElement);
            Focus(test, test.TextBox);

            Assert.True(router.CanExecute(null));
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(test.Window);
        }
    });

    [Fact]
    public Task OtherFocus_DelegatesToDocumentCommand() => HeadlessTestApp.RunAsync(async () =>
    {
        var test = ShowWindow();
        try
        {
            var canExecute = false;
            var documentExecuted = false;
            var textBoxActionCalled = false;
            var router = new EditCommandRouter(
                () => new RelayCommand(() => documentExecuted = true, () => canExecute),
                null, _ => textBoxActionCalled = true, test.FocusedElement);
            Focus(test, test.Button);

            Assert.False(router.CanExecute(null));
            canExecute = true;
            Assert.True(router.CanExecute(null));

            router.Execute(null);

            Assert.True(documentExecuted);
            Assert.False(textBoxActionCalled);
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(test.Window);
        }
    });

    [Fact]
    public Task Copy_WithTextBoxFocused_CopiesSelectedText() => HeadlessTestApp.RunAsync(async () =>
    {
        var test = ShowWindow();
        try
        {
            var documentExecuted = false;
            var router = new EditCommandRouter(
                () => new RelayCommand(() => documentExecuted = true), null, tb => tb.Copy(), test.FocusedElement);
            Focus(test, test.TextBox);
            test.TextBox.SelectionStart = 0;
            test.TextBox.SelectionEnd = 5;

            router.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("hello", await test.Window.Clipboard!.TryGetTextAsync());
            Assert.False(documentExecuted);
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(test.Window);
        }
    });

    [Fact]
    public Task Undo_WithTextBoxFocused_IsEnabledEvenWithoutDocumentHistory() => HeadlessTestApp.RunAsync(async () =>
    {
        var test = ShowWindow();
        try
        {
            var router = new EditCommandRouter(
                () => new RelayCommand(() => { }), () => false, tb => tb.Undo(), test.FocusedElement);
            Focus(test, test.Button);
            Assert.False(router.CanExecute(null));

            Focus(test, test.TextBox);

            Assert.True(router.CanExecute(null));
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(test.Window);
        }
    });

    [Fact]
    public Task NotifyStateChanged_RaisesCanExecuteChanged() => HeadlessTestApp.RunAsync(() =>
    {
        var router = new EditCommandRouter(() => new RelayCommand(() => { }), null, null, () => null);
        var raised = 0;
        router.CanExecuteChanged += (_, _) => raised++;

        router.NotifyStateChanged();

        Assert.Equal(1, raised);
        return Task.CompletedTask;
    });

    [Fact]
    public Task DocumentCommandCanExecuteChanged_IsRelayed() => HeadlessTestApp.RunAsync(() =>
    {
        var documentCommand = new RelayCommand(() => { });
        var router = new EditCommandRouter(() => documentCommand, null, null, () => null);
        object? sender = null;
        router.CanExecuteChanged += (s, _) => sender = s;

        documentCommand.NotifyCanExecuteChanged();

        Assert.Same(router, sender);
        return Task.CompletedTask;
    });
}
