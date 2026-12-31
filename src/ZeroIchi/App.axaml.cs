using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ZeroIchi.Controls;
using ZeroIchi.Infrastructure;
using ZeroIchi.Localization;
using ZeroIchi.Models;
using ZeroIchi.Services;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;

namespace ZeroIchi;

public sealed partial class App : Application
{
    private const string MacSystemFontFamilyName = ".AppleSystemUIFont";
    private static readonly int[] CjkFallbackCodepoints = ['漢', 'あ', 'ア', 'ㄅ', '한'];

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // The macOS backend takes the name and the application menu right after this, before the view model exists
        if (OperatingSystem.IsMacOS())
        {
            Name = "ZeroIchi";
            NativeMenu.SetMenu(this, new NativeMenu());
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        _ = Task.Run(MainWindowViewModel.WarmUpFileTypeDetection);
        var settings = new SettingsManager(new JsonSettingsStore(JsonSettingsStore.DefaultPath));
        Localizer.Instance.SetCulture(LanguageSetting.Resolve(settings.Current.Language));
        ApplyDefaultFontFamily();
        TextFlyoutStrings.Attach(Resources);
        PopupCorners.Register();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new ServiceCollection();
            services.AddSingleton(settings);
            services.AddSingleton(new RecentFiles(new JsonRecentFilesStore(JsonRecentFilesStore.DefaultPath)));
            services.AddSingleton<MainWindow>();
            services.AddSingleton<Window>(sp => sp.GetRequiredService<MainWindow>());
            services.AddSingleton<IShellWindow>(sp => sp.GetRequiredService<MainWindow>());
            services.AddSingleton<IDialogService, AvaloniaDialogService>();
            services.AddSingleton<IWindowService, AvaloniaWindowService>();
            services.AddSingleton<IClipboardService, AvaloniaClipboardService>();
            services.AddSingleton<MainWindowViewModel>();
            services.AddSingleton<ViewLocator>();

            var provider = services.BuildServiceProvider();
            DataTemplates.Add(provider.GetRequiredService<ViewLocator>());

            var window = provider.GetRequiredService<MainWindow>();
            var viewModel = provider.GetRequiredService<MainWindowViewModel>();
            window.DataContext = viewModel;
            if (OperatingSystem.IsMacOS())
                MacMenuBuilder.AddAppMenuItems(NativeMenu.GetMenu(this)!, viewModel);
            window.StartupFilePath = GetStartupFilePath(desktop.Args);
            WindowPlacementTracker.Attach(window, new JsonWindowPlacementStore(JsonWindowPlacementStore.DefaultPath),
                window.SidePanels, window.HexView);
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }

    internal static string? GetStartupFilePath(string[]? args) =>
        args is [var first, ..] && !string.IsNullOrWhiteSpace(first) ? Path.GetFullPath(first) : null;

    internal static CultureInfo SelectFontFallbackCulture(CultureInfo displayCulture, CultureInfo systemCulture) =>
        displayCulture.TwoLetterISOLanguageName == "ja" ? displayCulture : systemCulture;

    internal static List<string> SelectTextColumnFallbacks(string uiFontName, IEnumerable<string> matchedNames)
    {
        var names = new List<string>();
        foreach (var name in matchedNames)
        {
            if (name != uiFontName && !names.Contains(name))
                names.Add(name);
        }
        return names;
    }

    private void ApplyDefaultFontFamily()
    {
        var culture = SelectFontFallbackCulture(Localizer.Instance.Culture, CultureInfo.CurrentUICulture);
        var uiFontName = OperatingSystem.IsMacOS() ? MacSystemFontFamilyName : "Inter";
        var cjkNames = SelectTextColumnFallbacks(uiFontName, MatchCjkFallbacks(culture));
        TextColumnFonts.FallbackFamilyNames = cjkNames;
        TextColumnFonts.FallbackCulture = culture;

        var fontFamily = new FontFamily(string.Join(", ", cjkNames.Prepend(uiFontName)));
        Resources["DefaultFontFamily"] = fontFamily;
        Resources["ContentControlThemeFontFamily"] = fontFamily;
    }

    private static IEnumerable<string> MatchCjkFallbacks(CultureInfo culture)
    {
        foreach (var codepoint in CjkFallbackCodepoints)
        {
            if (FontManager.Current.TryMatchCharacter(
                    codepoint, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal,
                    null, culture, out var matched))
            {
                yield return GetFamilyName(matched);
            }
        }
    }

    // A matched typeface can name a family of a single weight, such as "Hiragino Sans W3", which has no bold face
    internal static string GetFamilyName(Typeface typeface) =>
        FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphTypeface) &&
        glyphTypeface.TypographicFamilyName is { Length: > 0 } name
            ? name
            : typeface.FontFamily.Name;
}
