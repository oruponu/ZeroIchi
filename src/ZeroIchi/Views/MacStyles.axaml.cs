using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace ZeroIchi.Views;

public sealed partial class MacStyles : Styles
{
    public MacStyles() => AvaloniaXamlLoader.Load(this);
}
