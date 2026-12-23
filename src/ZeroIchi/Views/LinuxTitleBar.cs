using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.VisualTree;
using System;

namespace ZeroIchi.Views;

// Avalonia's own title bar role hands every press to the window manager, so the app never sees a double click.
internal static class LinuxTitleBar
{
    private const double DragThreshold = 8;

    public static void Attach(Control titleBar, Action<PointerPressedEventArgs> beginMove, Action toggleMaximized)
    {
        PointerPressedEventArgs? press = null;
        var isFirstClick = false;

        titleBar.PointerPressed += (_, e) =>
        {
            // ClickCount also counts the clicks of other buttons
            var isSecondClick = isFirstClick && e.ClickCount > 1;
            press = null;
            isFirstClick = false;
            if (e.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed || !IsTitleBar(titleBar, e.Source as Visual))
                return;

            if (isSecondClick)
            {
                toggleMaximized();
            }
            else
            {
                press = e;
                isFirstClick = true;
            }
        };
        titleBar.PointerMoved += (_, e) =>
        {
            // The release does not arrive as one while another button is down
            if (!e.Properties.IsLeftButtonPressed)
                press = null;

            // Starting the move on the press alone would give the window manager the pointer and lose the second click
            if (press is not { } started || !HasTravelled(e.GetPosition(titleBar) - started.GetPosition(titleBar)))
                return;

            press = null;
            isFirstClick = false;
            beginMove(started);
        };
        titleBar.PointerReleased += (_, _) => press = null;
        titleBar.PointerCaptureLost += (_, _) => press = null;
    }

    private static bool HasTravelled(Vector distance) =>
        Math.Abs(distance.X) >= DragThreshold || Math.Abs(distance.Y) >= DragThreshold;

    // The menu and the buttons have roles of their own
    private static bool IsTitleBar(Control titleBar, Visual? source)
    {
        for (var visual = source; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual == titleBar)
                return true;
            if (WindowDecorationProperties.GetElementRole(visual) != WindowDecorationsElementRole.None)
                return false;
        }
        return false;
    }
}
