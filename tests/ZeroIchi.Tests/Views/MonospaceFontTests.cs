using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using ZeroIchi.Controls;
using ZeroIchi.Tests.ViewModels;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MonospaceFontTests : IDisposable
{
    private const string Yaml = """
        meta:
          id: zi
        seq:
          - id: magic
            contents: ZI
        """;

    static MonospaceFontTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public MonospaceFontTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private static Task RunAsync(Func<Task> test) => HeadlessTestApp.RunAsync(async () =>
    {
        var names = TextColumnFonts.FallbackFamilyNames;
        TextColumnFonts.FallbackFamilyNames = ["Yu Gothic UI"];
        var theme = new FluentTheme();
        Application.Current!.Styles.Add(theme);
        try
        {
            await test();
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
            TextColumnFonts.FallbackFamilyNames = names;
        }
    });

    private Task RunAsync(Action<MainWindowViewModel, MainWindow> test) => RunAsync(async () =>
    {
        var path = Path.Combine(_tempDir, "a.bin");
        File.WriteAllBytes(path, "ZI"u8.ToArray());
        var vm = MainWindowViewModelStructureUpdateTests.Create(
            MainWindowViewModelStructureUpdateTests.Registry(null, Yaml), TimeSpan.Zero);
        await vm.OpenFileAsync(path);
        await vm.StructureUpdate;
        var window = new MainWindow { DataContext = vm };
        try
        {
            window.Show();
            HeadlessTestApp.RunLayout();
            test(vm, window);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
            await HeadlessTestApp.CloseAsync(window);
        }
    });

    private static void AssertFallsBack(FontFamily family) =>
        Assert.Equal(["Roboto Mono", "Yu Gothic UI"], family.FamilyNames);

    [Fact]
    public Task SearchBox_FallsBackToTheFontsOfTheEditor() => RunAsync((vm, window) =>
    {
        vm.OpenSearchCommand.Execute(null);
        HeadlessTestApp.RunLayout();

        AssertFallsBack(window.SearchTextBox.FontFamily);
    });

    [Fact]
    public Task GoToOffsetBox_FallsBackToTheFontsOfTheEditor() => RunAsync((vm, window) =>
    {
        vm.OpenGoToOffsetCommand.Execute(null);
        HeadlessTestApp.RunLayout();

        AssertFallsBack(window.GoToOffsetTextBox.FontFamily);
    });

    [Fact]
    public Task StructureValues_FallBackToTheFontsOfTheEditor() => RunAsync((_, window) =>
    {
        var value = window.StructureTreeList.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "ZI");

        AssertFallsBack(value.FontFamily);
    });

    [Fact]
    public Task InspectorValues_FallBackToTheFontsOfTheEditor() => RunAsync((_, window) =>
    {
        var values = window.InspectorPane.GetVisualDescendants().OfType<TextBlock>()
            .Where(text => text.Classes.Contains("value")).ToList();

        Assert.NotEmpty(values);
        Assert.All(values, value => AssertFallsBack(value.FontFamily));
    });

    [Fact]
    public Task LicenseBody_FallsBackToTheFontsOfTheEditor() => RunAsync(async () =>
    {
        var dialog = new LicensesDialog();
        dialog.Show();
        HeadlessTestApp.RunLayout();
        try
        {
            AssertFallsBack(dialog.BodyText.FontFamily);
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(dialog);
        }
    });
}
