using Avalonia.Controls;
using System;

namespace ZeroIchi.Views;

internal static class DialogAppearance
{
    public static void Attach(Window dialog)
    {
        if (OperatingSystem.IsMacOS())
            MacAppearance.Apply(dialog);
        else
            DefaultButtonAccent.Attach(dialog);
        DialogAnimation.Attach(dialog);
    }
}
