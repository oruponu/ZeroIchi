using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowInspectorTests : IDisposable
{
    private const string LongestDouble = "-1.7976931348623157E+308";

    static MainWindowInspectorTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public MainWindowInspectorTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private Task RunAsync(Action<MainWindow> test) => HeadlessTestApp.RunAsync(async () =>
    {
        var path = Path.Combine(_tempDir, "a.bin");
        File.WriteAllBytes(path, [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xEF, 0xFF]);
        var vm = CreateViewModel();
        await vm.OpenFileAsync(path);
        var theme = new FluentTheme();
        Application.Current!.Styles.Add(theme);
        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 720 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            test(window);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
            await HeadlessTestApp.CloseAsync(window);
            Application.Current!.Styles.Remove(theme);
        }
    });

    private static bool IsLongestDoubleCut(MainWindow window) =>
        window.InspectorPane.GetVisualDescendants().OfType<TextBlock>()
            .Single(text => text.Text == LongestDouble)
            .TextLayout.TextLines[0].HasCollapsed;

    [Fact]
    public Task LongestDouble_AtTheDefaultWidth_IsNotCut() => RunAsync(window =>
        Assert.False(IsLongestDoubleCut(window)));

    [Fact]
    public Task LongestDouble_AtTheMinimumWidth_ShowsAnEllipsis() => RunAsync(window =>
    {
        window.SidePanels.Restore(null, 160);
        Dispatcher.UIThread.RunJobs();

        Assert.True(IsLongestDoubleCut(window));
    });

    [Fact]
    public Task UnreadableCharacter_IsShownAsADash() => RunAsync(window =>
    {
        var texts = window.InspectorPane.GetVisualDescendants().OfType<TextBlock>()
            .Where(text => text.DataContext is InspectorRow { Label: "UTF-8" })
            .Select(text => text.Text);

        Assert.Equal(["UTF-8", "—"], texts);
    });
}
