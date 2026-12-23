using Avalonia.Controls;
using Avalonia.Input;

namespace ZeroIchi.Views;

// Avalonia sends every key to the focused control, whichever window gets it. Its X11 backend never reports
// that a window has lost the focus, so a control of the owner would keep it while the dialog is open.
internal static class LinuxDialogFocus
{
    public static void Attach(Window dialog)
    {
        IInputElement? ownerFocus = null;

        dialog.Opened += (_, _) =>
        {
            ownerFocus = dialog.FocusManager.GetFocusedElement();
            // Without a focused control, keys go to the window that gets them
            dialog.FocusManager.Focus(null);
        };
        dialog.Closed += (_, _) => ownerFocus?.Focus();
    }
}
