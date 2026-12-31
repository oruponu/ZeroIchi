using Avalonia.Input;
using System.Collections.Generic;
using System.Linq;

namespace ZeroIchi.Views;

internal enum ShellCommand
{
    NewFile,
    OpenFile,
    SaveFile,
    SaveAsFile,
    CloseWindow,
    Undo,
    Redo,
    Cut,
    Copy,
    Paste,
    SelectAll,
    ToggleInsertMode,
    OpenSearch,
    FindNext,
    FindPrevious,
    OpenGoToOffset,
    ToggleStructureTree,
    ToggleInspector,
    IncreaseFontSize,
    DecreaseFontSize,
    ResetFontSize,
    ShowSettings,
    CloseOverlay,
    Minimize,
    Zoom,
}

internal sealed record Shortcut(ShellCommand Command, KeyGesture Gesture);

internal static class ShortcutMap
{
    private const KeyModifiers Ctrl = KeyModifiers.Control;
    private const KeyModifiers Cmd = KeyModifiers.Meta;
    private const KeyModifiers Shift = KeyModifiers.Shift;

    // The first row of each command is the one shown in menus.
    private static readonly Shortcut[] Windows =
    [
        new(ShellCommand.NewFile, new KeyGesture(Key.N, Ctrl)),
        new(ShellCommand.OpenFile, new KeyGesture(Key.O, Ctrl)),
        new(ShellCommand.SaveFile, new KeyGesture(Key.S, Ctrl)),
        new(ShellCommand.SaveAsFile, new KeyGesture(Key.S, Ctrl | Shift)),
        new(ShellCommand.Undo, new KeyGesture(Key.Z, Ctrl)),
        new(ShellCommand.Redo, new KeyGesture(Key.Y, Ctrl)),
        new(ShellCommand.Redo, new KeyGesture(Key.Z, Ctrl | Shift)),
        new(ShellCommand.Cut, new KeyGesture(Key.X, Ctrl)),
        new(ShellCommand.Copy, new KeyGesture(Key.C, Ctrl)),
        new(ShellCommand.Paste, new KeyGesture(Key.V, Ctrl)),
        new(ShellCommand.SelectAll, new KeyGesture(Key.A, Ctrl)),
        new(ShellCommand.ToggleInsertMode, new KeyGesture(Key.Insert)),
        new(ShellCommand.OpenSearch, new KeyGesture(Key.F, Ctrl)),
        new(ShellCommand.FindNext, new KeyGesture(Key.F3)),
        new(ShellCommand.FindPrevious, new KeyGesture(Key.F3, Shift)),
        new(ShellCommand.OpenGoToOffset, new KeyGesture(Key.G, Ctrl)),
        new(ShellCommand.ToggleStructureTree, new KeyGesture(Key.T, Ctrl)),
        new(ShellCommand.ToggleInspector, new KeyGesture(Key.I, Ctrl)),
        new(ShellCommand.IncreaseFontSize, new KeyGesture(Key.OemPlus, Ctrl)),
        new(ShellCommand.IncreaseFontSize, new KeyGesture(Key.OemPlus, Ctrl | Shift)),
        new(ShellCommand.DecreaseFontSize, new KeyGesture(Key.OemMinus, Ctrl)),
        new(ShellCommand.ResetFontSize, new KeyGesture(Key.D0, Ctrl)),
        new(ShellCommand.ResetFontSize, new KeyGesture(Key.NumPad0, Ctrl)),
        new(ShellCommand.ShowSettings, new KeyGesture(Key.OemComma, Ctrl)),
        new(ShellCommand.CloseOverlay, new KeyGesture(Key.Escape)),
    ];

    private static readonly Shortcut[] MacOS =
    [
        new(ShellCommand.NewFile, new KeyGesture(Key.N, Cmd)),
        new(ShellCommand.OpenFile, new KeyGesture(Key.O, Cmd)),
        new(ShellCommand.SaveFile, new KeyGesture(Key.S, Cmd)),
        new(ShellCommand.SaveAsFile, new KeyGesture(Key.S, Cmd | Shift)),
        new(ShellCommand.CloseWindow, new KeyGesture(Key.W, Cmd)),
        new(ShellCommand.Undo, new KeyGesture(Key.Z, Cmd)),
        new(ShellCommand.Redo, new KeyGesture(Key.Z, Cmd | Shift)),
        new(ShellCommand.Cut, new KeyGesture(Key.X, Cmd)),
        new(ShellCommand.Copy, new KeyGesture(Key.C, Cmd)),
        new(ShellCommand.Paste, new KeyGesture(Key.V, Cmd)),
        new(ShellCommand.SelectAll, new KeyGesture(Key.A, Cmd)),
        new(ShellCommand.OpenSearch, new KeyGesture(Key.F, Cmd)),
        new(ShellCommand.FindNext, new KeyGesture(Key.G, Cmd)),
        new(ShellCommand.FindPrevious, new KeyGesture(Key.G, Cmd | Shift)),
        new(ShellCommand.OpenGoToOffset, new KeyGesture(Key.L, Cmd)),
        new(ShellCommand.ToggleStructureTree, new KeyGesture(Key.T, Cmd)),
        new(ShellCommand.ToggleInspector, new KeyGesture(Key.I, Cmd)),
        // The menu registers Add as "+" but OemPlus as "=", which is on another key of a Japanese keyboard
        new(ShellCommand.IncreaseFontSize, new KeyGesture(Key.Add, Cmd)),
        new(ShellCommand.IncreaseFontSize, new KeyGesture(Key.OemPlus, Cmd)),
        new(ShellCommand.IncreaseFontSize, new KeyGesture(Key.OemPlus, Cmd | Shift)),
        new(ShellCommand.DecreaseFontSize, new KeyGesture(Key.OemMinus, Cmd)),
        new(ShellCommand.DecreaseFontSize, new KeyGesture(Key.Subtract, Cmd)),
        new(ShellCommand.ResetFontSize, new KeyGesture(Key.D0, Cmd)),
        new(ShellCommand.ResetFontSize, new KeyGesture(Key.NumPad0, Cmd)),
        new(ShellCommand.ShowSettings, new KeyGesture(Key.OemComma, Cmd)),
        new(ShellCommand.CloseOverlay, new KeyGesture(Key.Escape)),
        new(ShellCommand.Minimize, new KeyGesture(Key.M, Cmd)),
    ];

    public static IReadOnlyList<Shortcut> For(bool isMacOS) => isMacOS ? MacOS : Windows;

    public static KeyGesture? Primary(ShellCommand command, bool isMacOS) =>
        For(isMacOS).FirstOrDefault(shortcut => shortcut.Command == command)?.Gesture;

    public static bool IsEditCommand(ShellCommand command) => command is
        ShellCommand.Undo or ShellCommand.Redo or ShellCommand.Cut or ShellCommand.Copy
        or ShellCommand.Paste or ShellCommand.SelectAll or ShellCommand.ToggleInsertMode;
}
