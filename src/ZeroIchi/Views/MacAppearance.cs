using Avalonia.Controls;

namespace ZeroIchi.Views;

internal static class MacAppearance
{
    public static void Apply(Window window) => window.Styles.Add(new MacStyles());
}
