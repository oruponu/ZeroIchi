using System.Runtime.CompilerServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZeroIchi.Tests.ViewModels;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowStructureTreeTests : IDisposable
{
    static MainWindowStructureTreeTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private const string Yaml = """
        meta:
          id: zi
        seq:
          - id: magic
            contents: ZI
          - id: hdr
            type: hdr
        types:
          hdr:
            seq:
              - id: len
                type: u1
        """;

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public MainWindowStructureTreeTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private Task RunAsync(Action<MainWindowViewModel, MainWindow> action)
        => RunAsync((vm, window) =>
        {
            action(vm, window);
            return Task.CompletedTask;
        });

    private async Task RunAsync(Func<MainWindowViewModel, MainWindow, Task> action)
    {
        var path = Path.Combine(_tempDir, "a.bin");
        File.WriteAllBytes(path, "ZI\u0005"u8.ToArray());
        var vm = MainWindowViewModelStructureUpdateTests.Create(
            MainWindowViewModelStructureUpdateTests.Registry(null, Yaml), TimeSpan.Zero);
        await vm.OpenFileAsync(path);
        await vm.StructureUpdate;
        // The headless app has no theme, so the list creates no rows without one
        var theme = new FluentTheme();
        Application.Current!.Styles.Add(theme);
        var window = new MainWindow { DataContext = vm, Width = 900, Height = 400 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            await action(vm, window);
        }
        finally
        {
            await vm.DisposeDocumentAsync();
            window.Close();
            Application.Current!.Styles.Remove(theme);
        }
    }

    private static ListBoxItem Row(MainWindow window, string name) =>
        window.GetVisualDescendants()
            .OfType<ListBoxItem>()
            .Single(i => i.DataContext is StructureTreeItem { Name: var n } && n == name);

    private static void Click(MainWindow window, Visual target)
    {
        var center = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void ClickExpandButton(MainWindow window, string name) =>
        Click(window, Row(window, name).GetVisualDescendants().OfType<Button>().Single());

    private static void SelectInsideMagic(MainWindowViewModel vm)
    {
        vm.CursorPosition = 1;
        vm.SelectionStart = 1;
        vm.SelectionLength = 1;
        Assert.Equal("magic", vm.SelectedStructureItem?.Name);
    }

    [Fact]
    public Task ClickingTheSelectedNode_SelectsItsRange() => HeadlessTestApp.RunAsync(() => RunAsync((vm, window) =>
    {
        SelectInsideMagic(vm);

        Click(window, Row(window, "magic"));

        Assert.Equal((0L, 0L, 2L), (vm.CursorPosition, vm.SelectionStart, vm.SelectionLength));
    }));

    [Fact]
    public Task ClickingTheExpandButton_KeepsTheSelection() => HeadlessTestApp.RunAsync(() => RunAsync((vm, window) =>
    {
        SelectInsideMagic(vm);

        ClickExpandButton(window, "hdr");

        Assert.Contains(vm.StructureTreeItems, i => i.Name == "len");
        Assert.Equal((1L, 1L, 1L), (vm.CursorPosition, vm.SelectionStart, vm.SelectionLength));
    }));

    [Fact]
    public Task CollapsingAndExpandingANode_RestoresTheSelectedChild() => HeadlessTestApp.RunAsync(() => RunAsync((vm, window) =>
    {
        ClickExpandButton(window, "hdr");
        Click(window, Row(window, "len"));

        ClickExpandButton(window, "hdr");
        Assert.True(Row(window, "hdr").IsSelected);

        ClickExpandButton(window, "hdr");
        Assert.True(Row(window, "len").IsSelected);
        Assert.False(Row(window, "hdr").IsSelected);
        Assert.Equal((2L, 2L, 1L), (vm.CursorPosition, vm.SelectionStart, vm.SelectionLength));
    }));

    [Fact]
    public Task ExpandingANode_AfterClickingItWhileSelected_KeepsItSelected() => HeadlessTestApp.RunAsync(() => RunAsync((vm, window) =>
    {
        vm.CursorPosition = 2;
        Assert.True(Row(window, "hdr").IsSelected);

        Click(window, Row(window, "hdr"));
        ClickExpandButton(window, "hdr");

        Assert.True(Row(window, "hdr").IsSelected);
    }));

    [Fact]
    public Task OpeningAFileWithoutStructure_ReleasesTheOldTreeItems() => HeadlessTestApp.RunAsync(() => RunAsync(async (vm, window) =>
    {
        SelectInsideMagic(vm);
        var items = WeakItems(vm);
        var path = Path.Combine(_tempDir, "b.bin");
        File.WriteAllBytes(path, "XY"u8.ToArray());

        await vm.OpenFileAsync(path);
        await vm.StructureUpdate;
        Dispatcher.UIThread.RunJobs();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.Empty(vm.StructureTreeItems);
        Assert.All(items, item => Assert.False(item.TryGetTarget(out _)));
    }));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<StructureTreeItem>[] WeakItems(MainWindowViewModel vm) =>
        [.. vm.StructureTreeItems.Select(i => new WeakReference<StructureTreeItem>(i))];
}
