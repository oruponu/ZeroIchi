using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowKeyBindingTests
{
    [Fact]
    public Task MenuInputGestures_HaveKeyBindings() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false);

        var menuGestures = window.GetLogicalDescendants()
            .OfType<MenuItem>()
            .Select(item => item.InputGesture)
            .OfType<KeyGesture>()
            .ToList();
        var boundGestures = window.KeyBindings.Select(binding => binding.Gesture).ToList();

        Assert.NotEmpty(menuGestures);
        Assert.All(menuGestures, gesture => Assert.Contains(gesture, boundGestures));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Windows_KeyBindingsCoverShortcutMap() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false);

        var boundGestures = window.KeyBindings.Select(binding => binding.Gesture).ToHashSet();
        var mappedGestures = ShortcutMap.For(isMacOS: false).Select(shortcut => shortcut.Gesture).ToHashSet();

        Assert.Equal(mappedGestures, boundGestures);
        Assert.Equal(mappedGestures.Count, window.KeyBindings.Count);
        return Task.CompletedTask;
    });

    [Fact]
    public Task MacOS_KeyBindingsContainOnlyGesturesOutsideTheMenu() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: true);

        KeyGesture[] expected =
        [
            new(Key.Escape),
            new(Key.OemPlus, KeyModifiers.Meta),
            new(Key.OemPlus, KeyModifiers.Meta | KeyModifiers.Shift),
            new(Key.Subtract, KeyModifiers.Meta),
            new(Key.NumPad0, KeyModifiers.Meta),
        ];
        Assert.Equal(expected.Length, window.KeyBindings.Count);
        Assert.Equal(expected.ToHashSet(), window.KeyBindings.Select(binding => binding.Gesture!).ToHashSet());
        return Task.CompletedTask;
    });

    [Fact]
    public Task ResolveCommand_EditCommandsAreRoutedOnlyOnMacOS() => HeadlessTestApp.RunAsync(() =>
    {
        var vm = CreateViewModel();
        var windows = new MainWindow(isMacOS: false) { DataContext = vm };
        var macOS = new MainWindow(isMacOS: true) { DataContext = vm };

        Assert.Same(vm.CopyCommand, windows.ResolveCommand(ShellCommand.Copy));
        Assert.IsType<EditCommandRouter>(macOS.ResolveCommand(ShellCommand.Copy));
        Assert.Same(macOS.ResolveCommand(ShellCommand.Copy), macOS.ResolveCommand(ShellCommand.Copy));
        Assert.Same(vm.SaveFileCommand, macOS.ResolveCommand(ShellCommand.SaveFile));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ResolveCommand_WindowCommandsChangeTheWindowState() => HeadlessTestApp.RunAsync(async () =>
    {
        var window = new MainWindow(isMacOS: true) { DataContext = CreateViewModel() };
        window.Show();
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.ResolveCommand(ShellCommand.Zoom).Execute(null);
        Assert.Equal(WindowState.Maximized, window.WindowState);
        window.ResolveCommand(ShellCommand.Zoom).Execute(null);
        Assert.Equal(WindowState.Normal, window.WindowState);
        window.ResolveCommand(ShellCommand.Minimize).Execute(null);
        Assert.Equal(WindowState.Minimized, window.WindowState);
        window.ResolveCommand(ShellCommand.CloseWindow).Execute(null);
        await HeadlessTestApp.WaitUntilAsync(() => closed);
    });

    [Fact]
    public Task Windows_KeyBindings_MatchShortcutMapAndWrapEditCommandsAsTextInputAware() => HeadlessTestApp.RunAsync(() =>
    {
        var window = new MainWindow(isMacOS: false) { DataContext = CreateViewModel() };
        var commands = ShortcutMap.For(isMacOS: false).ToDictionary(shortcut => shortcut.Gesture, shortcut => shortcut.Command);

        Assert.All(window.KeyBindings, binding =>
        {
            var command = commands[binding.Gesture!];
            if (ShortcutMap.IsEditCommand(command))
                Assert.IsType<TextInputAwareCommand>(binding.Command);
            else
                Assert.Same(window.ResolveCommand(command), binding.Command);
        });
        return Task.CompletedTask;
    });
}
