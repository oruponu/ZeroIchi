using Avalonia.Input;
using ZeroIchi.Views;

namespace ZeroIchi.Tests.Views;

public sealed class ShortcutMapTests
{
    [Fact]
    public void Windows_MatchesCurrentGestures()
    {
        (ShellCommand, string)[] expected =
        [
            (ShellCommand.NewFile, "Ctrl+N"),
            (ShellCommand.OpenFile, "Ctrl+O"),
            (ShellCommand.SaveFile, "Ctrl+S"),
            (ShellCommand.SaveAsFile, "Ctrl+Shift+S"),
            (ShellCommand.OpenSearch, "Ctrl+F"),
            (ShellCommand.OpenGoToOffset, "Ctrl+G"),
            (ShellCommand.ToggleStructureTree, "Ctrl+T"),
            (ShellCommand.ToggleInspector, "Ctrl+I"),
            (ShellCommand.ShowSettings, "Ctrl+OemComma"),
            (ShellCommand.FindNext, "F3"),
            (ShellCommand.FindPrevious, "Shift+F3"),
            (ShellCommand.CloseOverlay, "Escape"),
            (ShellCommand.Undo, "Ctrl+Z"),
            (ShellCommand.Redo, "Ctrl+Shift+Z"),
            (ShellCommand.Redo, "Ctrl+Y"),
            (ShellCommand.Copy, "Ctrl+C"),
            (ShellCommand.Cut, "Ctrl+X"),
            (ShellCommand.Paste, "Ctrl+V"),
            (ShellCommand.SelectAll, "Ctrl+A"),
            (ShellCommand.ToggleInsertMode, "Insert"),
            (ShellCommand.IncreaseFontSize, "Ctrl+OemPlus"),
            (ShellCommand.IncreaseFontSize, "Ctrl+Shift+OemPlus"),
            (ShellCommand.DecreaseFontSize, "Ctrl+OemMinus"),
            (ShellCommand.ResetFontSize, "Ctrl+D0"),
            (ShellCommand.ResetFontSize, "Ctrl+NumPad0"),
        ];

        var actual = ShortcutMap.For(isMacOS: false);

        Assert.Equal(expected.Length, actual.Count);
        Assert.Equal(
            expected.Select(e => new Shortcut(e.Item1, KeyGesture.Parse(e.Item2))).ToHashSet(),
            actual.ToHashSet());
    }

    [Fact]
    public void Windows_PrimaryIsTheGestureShownInTheMenu()
    {
        Assert.Equal(new KeyGesture(Key.Y, KeyModifiers.Control), ShortcutMap.Primary(ShellCommand.Redo, isMacOS: false));
        Assert.Null(ShortcutMap.Primary(ShellCommand.CloseWindow, isMacOS: false));
        Assert.Null(ShortcutMap.Primary(ShellCommand.Zoom, isMacOS: false));
    }

    [Fact]
    public void MacOS_UsesMetaAndMacConventions()
    {
        Assert.Equal(new KeyGesture(Key.Z, KeyModifiers.Meta | KeyModifiers.Shift), ShortcutMap.Primary(ShellCommand.Redo, isMacOS: true));
        Assert.Equal(new KeyGesture(Key.G, KeyModifiers.Meta), ShortcutMap.Primary(ShellCommand.FindNext, isMacOS: true));
        Assert.Equal(new KeyGesture(Key.G, KeyModifiers.Meta | KeyModifiers.Shift), ShortcutMap.Primary(ShellCommand.FindPrevious, isMacOS: true));
        Assert.Equal(new KeyGesture(Key.L, KeyModifiers.Meta), ShortcutMap.Primary(ShellCommand.OpenGoToOffset, isMacOS: true));
        Assert.Equal(new KeyGesture(Key.W, KeyModifiers.Meta), ShortcutMap.Primary(ShellCommand.CloseWindow, isMacOS: true));
        Assert.Equal(new KeyGesture(Key.M, KeyModifiers.Meta), ShortcutMap.Primary(ShellCommand.Minimize, isMacOS: true));
        Assert.Null(ShortcutMap.Primary(ShellCommand.ToggleInsertMode, isMacOS: true));
        Assert.Null(ShortcutMap.Primary(ShellCommand.Zoom, isMacOS: true));
    }

    [Fact]
    public void MacOS_HasNoControlModifier()
    {
        Assert.All(ShortcutMap.For(isMacOS: true),
            shortcut => Assert.False(shortcut.Gesture.KeyModifiers.HasFlag(KeyModifiers.Control), shortcut.ToString()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoDuplicateGesturesPerPlatform(bool isMacOS)
    {
        var gestures = ShortcutMap.For(isMacOS).Select(shortcut => shortcut.Gesture).ToList();

        Assert.Equal(gestures.Count, gestures.Distinct().Count());
    }

    [Fact]
    public void IsEditCommand_IsTrueOnlyForTextEditingCommands()
    {
        ShellCommand[] editCommands =
        [
            ShellCommand.Undo, ShellCommand.Redo, ShellCommand.Cut, ShellCommand.Copy,
            ShellCommand.Paste, ShellCommand.SelectAll, ShellCommand.ToggleInsertMode,
        ];

        Assert.All(Enum.GetValues<ShellCommand>(),
            command => Assert.Equal(editCommands.Contains(command), ShortcutMap.IsEditCommand(command)));
    }
}
