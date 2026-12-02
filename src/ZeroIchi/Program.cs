using Avalonia;
using Avalonia.Media.Fonts;
using Avalonia.Rendering.Composition;
using System;
using System.Text;

namespace ZeroIchi;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .ConfigureFonts(fontManager =>
            {
                fontManager.AddFontCollection(new EmbeddedFontCollection(
                    new Uri("fonts:App", UriKind.Absolute),
                    new Uri("avares://ZeroIchi/Assets/Fonts", UriKind.Absolute)));
            })
            // Clipping to multiple dirty rects slows down redrawing the hex view several times over
            .With(new CompositionOptions { UseRegionDirtyRectClipping = false })
            // The macOS application menu gets localized Hide, Show All and Quit items from MacMenuBuilder instead
            .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true })
            .LogToTrace();
}
