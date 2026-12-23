using Avalonia.Controls;
using System;

namespace ZeroIchi.Views;

internal static class DialogAppearance
{
    public static void Attach(Window dialog) =>
        Attach(dialog, OperatingSystem.IsMacOS(), OperatingSystem.IsLinux());

    internal static void Attach(Window dialog, bool isMacOS, bool isLinux)
    {
        if (isMacOS)
        {
            MacAppearance.Apply(dialog);
        }
        else
        {
            if (isLinux)
            {
                dialog.Styles.Add(new LinuxStyles());
                LinuxDialogFocus.Attach(dialog);
            }
            DefaultButtonAccent.Attach(dialog);
        }
        DialogAnimation.Attach(dialog);
    }
}
