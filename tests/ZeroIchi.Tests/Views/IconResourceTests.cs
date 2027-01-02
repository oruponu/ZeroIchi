using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using ZeroIchi.Tests.Localization;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class IconResourceTests
{
    private static readonly string[] IconKeys =
    [
        "IconChromeMinimize", "IconChromeMaximize", "IconChromeRestore", "IconClose", "IconChevronUp",
        "IconChevronDown", "IconCopy", "IconGo", "IconCaretUp", "IconCaretDown", "IconCaretLeft", "IconCaretRight",
        "IconCollapseAll", "IconStructureGroup", "IconStructureText", "IconStructureNumber", "IconStructureBytes",
        "IconList",
    ];

    [Fact]
    public void Axaml_DoesNotUseSegoeIconFonts()
    {
        var sources = Directory.EnumerateFiles(Path.Combine(RepositoryRoot.FullName, "src", "ZeroIchi"), "*.axaml",
            SearchOption.AllDirectories);

        foreach (var path in sources)
        {
            var text = File.ReadAllText(path);
            Assert.DoesNotContain("Segoe MDL2 Assets", text);
            Assert.DoesNotContain("Segoe Fluent Icons", text);
        }
    }

    [Fact]
    public Task IconResources_AreStreamGeometries() => HeadlessTestApp.RunAsync(() =>
    {
        var icons = (ResourceDictionary)AvaloniaXamlLoader.Load(new Uri("avares://ZeroIchi/Views/Icons.axaml"));

        Assert.All(IconKeys, key =>
        {
            Assert.True(icons.TryGetResource(key, null, out var value), key);
            Assert.IsType<StreamGeometry>(value);
        });
        return Task.CompletedTask;
    });
}
