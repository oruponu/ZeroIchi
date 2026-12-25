using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZeroIchi.ViewModels;
using ZeroIchi.Views;
using static ZeroIchi.Tests.ViewModelTestFactory;

namespace ZeroIchi.Tests.Views;

[Collection(HeadlessTestApp.Collection)]
public sealed class MainWindowSidePanelTests
{
    static MainWindowSidePanelTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static Task RunAsync(Action<MainWindowViewModel, MainWindow> test) => HeadlessTestApp.RunAsync(async () =>
    {
        var vm = CreateViewModel();
        var window = new MainWindow(isMacOS: false) { DataContext = vm, Width = 1280, Height = 500 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            test(vm, window);
        }
        finally
        {
            await HeadlessTestApp.CloseAsync(window);
        }
    });

    private static (double Structure, double Inspector) Widths(MainWindow window) =>
        (ColumnWidth(window, 0), ColumnWidth(window, 4));

    private static double ColumnWidth(MainWindow window, int column) =>
        window.PanelGrid.ColumnDefinitions[column].ActualWidth;

    private static Point CenterOf(MainWindow window, Visual target) =>
        target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;

    private static void Drag(MainWindow window, GridSplitter grip, double distance)
    {
        var start = CenterOf(window, grip);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(distance / 2, 0));
        window.MouseMove(start + new Point(distance, 0));
        window.MouseUp(start + new Point(distance, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(MainWindow window, GridSplitter grip)
    {
        var center = CenterOf(window, grip);
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void DoubleClick(MainWindow window, GridSplitter grip)
    {
        Click(window, grip);
        Click(window, grip);
    }

    private static void Press(MainWindow window, Key key, PhysicalKey physicalKey)
    {
        window.KeyPress(key, RawInputModifiers.None, physicalKey, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Resize(MainWindow window, double width)
    {
        window.Width = width;
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    private static object? FocusedElement(MainWindow window) => window.FocusManager?.GetFocusedElement();

    [Fact]
    public Task Panels_StartAtTheDefaultWidths() => RunAsync((_, window) =>
        Assert.Equal((260, 240), Widths(window)));

    [Fact]
    public Task DraggingAGrip_ResizesThePanelBesideIt() => RunAsync((_, window) =>
    {
        Drag(window, window.StructureGrip, 100);
        Drag(window, window.InspectorGrip, -60);

        Assert.Equal((360, 300), Widths(window));
    });

    [Fact]
    public Task DraggingAGrip_StopsAtTheMinimumWidths() => RunAsync((_, window) =>
    {
        Drag(window, window.StructureGrip, -2000);
        Assert.Equal((160, 240), Widths(window));

        Drag(window, window.StructureGrip, 2000);
        Assert.Equal((816, 240), Widths(window));
    });

    [Fact]
    public Task ArrowKeys_OnAFocusedGrip_ResizeThePanel() => RunAsync((_, window) =>
    {
        Assert.True(KeyboardNavigation.GetIsTabStop(window.StructureGrip));
        Assert.True(window.StructureGrip.Focus(NavigationMethod.Tab));

        Press(window, Key.Right, PhysicalKey.ArrowRight);

        Assert.Equal((270, 240), Widths(window));
    });

    [Fact]
    public Task DoubleClickingAGrip_ResetsOnlyThatPanel() => RunAsync((_, window) =>
    {
        Drag(window, window.StructureGrip, 100);
        Drag(window, window.InspectorGrip, -60);

        DoubleClick(window, window.StructureGrip);

        Assert.Equal((260, 300), Widths(window));
    });

    [Fact]
    public Task DoubleClickingAGrip_WhileNarrowed_TakesEffectWhenThereIsRoom() => RunAsync((_, window) =>
    {
        Drag(window, window.StructureGrip, 100);
        Resize(window, 660);

        DoubleClick(window, window.StructureGrip);
        Assert.Equal((196, 240), Widths(window));

        Resize(window, 1280);
        Assert.Equal((260, 240), Widths(window));
    });

    [Fact]
    public Task DoubleClickingAGrip_WithoutRoom_TakesEffectWhenThereIsRoom() => RunAsync((_, window) =>
    {
        Drag(window, window.StructureGrip, -2000);
        Drag(window, window.InspectorGrip, 2000);
        Resize(window, 544);

        DoubleClick(window, window.StructureGrip);
        Assert.Equal((160, 160), Widths(window));

        Resize(window, 1280);
        Assert.Equal((260, 160), Widths(window));
    });

    [Fact]
    public Task DoubleClickingAGrip_IgnoresMovementBeforeTheRelease() => RunAsync((_, window) =>
    {
        Drag(window, window.StructureGrip, 100);
        var center = CenterOf(window, window.StructureGrip);

        Click(window, window.StructureGrip);
        window.MouseDown(center, MouseButton.Left);
        window.MouseMove(center + new Point(2, 0));
        window.MouseUp(center + new Point(2, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((260, 240), Widths(window));
    });

    [Fact]
    public Task DoubleClickingAGrip_WithAPixelBetweenTheClicks_ResetsThePanel() => RunAsync((_, window) =>
    {
        Drag(window, window.StructureGrip, 100);
        var center = CenterOf(window, window.StructureGrip);

        foreach (var x in new[] { -1.5, -0.5 })
        {
            window.MouseDown(center + new Point(x, 0), MouseButton.Left);
            window.MouseUp(center + new Point(x, 0), MouseButton.Left);
        }
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((260, 240), Widths(window));
    });

    [Fact]
    public Task Dragging_ReturnsFocusToTheEditor() => RunAsync((_, window) =>
    {
        window.HexView.Focus();

        Drag(window, window.StructureGrip, 40);

        Assert.Same(window.HexView, FocusedElement(window));
    });

    [Fact]
    public Task DoubleClickingAGrip_ReturnsFocusToTheEditor() => RunAsync((_, window) =>
    {
        window.HexView.Focus();

        DoubleClick(window, window.StructureGrip);

        Assert.Same(window.HexView, FocusedElement(window));
    });

    [Fact]
    public Task Dragging_WhenNothingHadFocus_FocusesTheEditor() => RunAsync((vm, window) =>
    {
        window.StructureGrip.Focus(NavigationMethod.Tab);
        vm.ToggleStructureTreeCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(FocusedElement(window));

        Drag(window, window.InspectorGrip, -40);

        Assert.Same(window.HexView, FocusedElement(window));
    });

    [Fact]
    public Task HiddenPanel_LeavesNoGapAndComesBackAtItsWidth() => RunAsync((vm, window) =>
    {
        Drag(window, window.StructureGrip, 100);

        vm.ToggleStructureTreeCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((0, 0, 1022), (ColumnWidth(window, 0), ColumnWidth(window, 1), ColumnWidth(window, 2)));

        Resize(window, 440);
        Assert.Equal(222, ColumnWidth(window, 4));
        Drag(window, window.InspectorGrip, 20);
        Assert.Equal(202, ColumnWidth(window, 4));

        Resize(window, 1280);
        vm.ToggleStructureTreeCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((360, 202), Widths(window));
    });

    [Fact]
    public Task NarrowingTheWindow_ShrinksTheStructurePanelFirst() => RunAsync((_, window) =>
    {
        Resize(window, 660);
        Assert.Equal((196, 240), Widths(window));

        Resize(window, 600);
        Assert.Equal((160, 216), Widths(window));

        Resize(window, 1280);
        Assert.Equal((260, 240), Widths(window));
    });

    [Theory]
    [InlineData(false, 210)]
    [InlineData(true, 230)]
    public Task MovingAGrip_WhileNarrowed_KeepsTheVisibleWidths(bool useKeyboard, double expectedInspector) => RunAsync((_, window) =>
    {
        Resize(window, 660);

        if (useKeyboard)
        {
            window.InspectorGrip.Focus(NavigationMethod.Tab);
            Press(window, Key.Right, PhysicalKey.ArrowRight);
        }
        else
        {
            Drag(window, window.InspectorGrip, 30);
        }
        Resize(window, 1280);

        Assert.Equal((196, expectedInspector), Widths(window));
    });

    [Fact]
    public Task ClickingAGrip_WhileNarrowed_KeepsTheRememberedWidths() => RunAsync((_, window) =>
    {
        Resize(window, 660);

        Click(window, window.InspectorGrip);
        Resize(window, 1280);

        Assert.Equal((260, 240), Widths(window));
    });

    [Theory]
    [InlineData(1, 260, 240)]
    [InlineData(1.25, 260, 240)]
    [InlineData(1, 260.5, 240.5)]
    [InlineData(1.5, 301.33, 240)]
    public Task ClickingAGrip_WithAVerticalShake_KeepsTheRememberedWidths(double scaling, double structure, double inspector) => RunAsync((_, window) =>
    {
        window.SetRenderScaling(scaling);
        window.SidePanels.Restore(structure, inspector);
        Resize(window, 640);
        var center = CenterOf(window, window.StructureGrip);

        window.MouseDown(center, MouseButton.Left);
        window.MouseMove(center + new Point(0, 1));
        window.MouseUp(center + new Point(0, 1), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((structure, inspector), (window.SidePanels.StructureWidth, window.SidePanels.InspectorWidth));
    });

    [Fact]
    public Task CancelledDrag_AfterAnotherKey_KeepsTheRememberedWidths() => RunAsync((_, window) =>
    {
        Resize(window, 660);
        var start = CenterOf(window, window.InspectorGrip);

        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(30, 0));
        Press(window, Key.LeftShift, PhysicalKey.ShiftLeft);
        Press(window, Key.Escape, PhysicalKey.Escape);
        window.MouseUp(start + new Point(30, 0), MouseButton.Left);
        Resize(window, 1280);

        Assert.Equal((260, 240), Widths(window));
    });

    [Fact]
    public Task CancelledDrag_WhileNarrowed_KeepsTheRememberedWidths() => RunAsync((_, window) =>
    {
        Resize(window, 660);
        var start = CenterOf(window, window.InspectorGrip);

        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(30, 0));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((196, 210), Widths(window));
        Press(window, Key.Escape, PhysicalKey.Escape);
        window.MouseUp(start + new Point(30, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((196, 240), Widths(window));

        Resize(window, 1280);
        Assert.Equal((260, 240), Widths(window));
    });

    [Theory]
    [InlineData(null, 260, 240)]
    [InlineData(0.0, 260, 240)]
    [InlineData(-5.0, 260, 240)]
    [InlineData(100.0, 160, 160)]
    [InlineData(500.0, 500, 500)]
    [InlineData(double.PositiveInfinity, 260, 240)]
    public Task Restore_CorrectsInvalidWidths(double? saved, double expectedStructure, double expectedInspector) => RunAsync((_, window) =>
    {
        window.SidePanels.Restore(saved, saved);

        Assert.Equal((expectedStructure, expectedInspector),
            (window.SidePanels.StructureWidth, window.SidePanels.InspectorWidth));
    });

    [Fact]
    public Task Restore_WidthLargerThanTheWindow_LeavesRoomForTheEditor() => RunAsync((_, window) =>
    {
        window.SidePanels.Restore(5000, 240);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((816, 240), Widths(window));
        Assert.Equal(5000, window.SidePanels.StructureWidth);
    });

    [Fact]
    public Task SearchBar_DoesNotCoverTheStructureGrip() => RunAsync((vm, window) =>
    {
        Resize(window, 600);
        vm.OpenSearchCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();

        var point = new Point(CenterOf(window, window.StructureGrip).X, CenterOf(window, window.SearchBar).Y);
        var hit = window.InputHitTest(point) as Visual;

        Assert.Contains(window.StructureGrip, hit!.GetSelfAndVisualAncestors());
    });
}
