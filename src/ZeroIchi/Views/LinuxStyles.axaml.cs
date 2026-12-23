using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace ZeroIchi.Views;

public sealed partial class LinuxStyles : Styles
{
    public LinuxStyles() => AvaloniaXamlLoader.Load(this);
}
