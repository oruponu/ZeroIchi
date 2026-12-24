using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using System;

namespace ZeroIchi.Views;

public sealed class SidePanels
{
    public const double DefaultStructureWidth = 260;
    public const double DefaultInspectorWidth = 240;
    private const double MaxRestoredWidth = 100_000;
    private const double RoundingTolerance = 0.5;

    private readonly Grid _grid;
    private readonly Control _structurePane;
    private readonly Control _inspectorPane;
    private readonly Control _editor;
    private readonly ColumnDefinition _structureColumn;
    private readonly ColumnDefinition _inspectorColumn;
    private SidePanelWidths _applied;
    private bool _isDragging;
    private bool _gripTookFocus;
    private IInputElement? _previousFocus;

    public SidePanels(Grid grid, Control structurePane, GridSplitter structureGrip, Control inspectorPane,
        GridSplitter inspectorGrip, Control editor)
    {
        _grid = grid;
        _structurePane = structurePane;
        _inspectorPane = inspectorPane;
        _editor = editor;
        _structureColumn = grid.ColumnDefinitions[0];
        _inspectorColumn = grid.ColumnDefinitions[4];
        grid.ColumnDefinitions[2].MinWidth = SidePanelFitter.MinEditorWidth;

        grid.SizeChanged += (_, _) => ApplyWidths();
        structurePane.PropertyChanged += OnPanePropertyChanged;
        inspectorPane.PropertyChanged += OnPanePropertyChanged;
        AttachGrip(structureGrip, () => StructureWidth = DefaultStructureWidth);
        AttachGrip(inspectorGrip, () => InspectorWidth = DefaultInspectorWidth);
        ApplyWidths();
    }

    public double StructureWidth { get; private set; } = DefaultStructureWidth;

    public double InspectorWidth { get; private set; } = DefaultInspectorWidth;

    public void Restore(double? structureWidth, double? inspectorWidth)
    {
        StructureWidth = Correct(structureWidth, DefaultStructureWidth);
        InspectorWidth = Correct(inspectorWidth, DefaultInspectorWidth);
        ApplyWidths();
    }

    private static double Correct(double? width, double defaultWidth) =>
        width is > 0 and <= MaxRestoredWidth ? Math.Max(width.Value, SidePanelFitter.MinPanelWidth) : defaultWidth;

    private void AttachGrip(GridSplitter grip, Action resetWidth)
    {
        grip.GotFocus += OnGripGotFocus;
        grip.DragStarted += (_, _) => _isDragging = true;
        grip.DragCompleted += (_, _) =>
        {
            _isDragging = false;
            KeepMovedWidths();
            ReturnFocus();
        };
        grip.AddHandler(InputElement.KeyDownEvent, OnGripKeyDown, handledEventsToo: true);
        grip.DoubleTapped += (_, e) =>
        {
            // Ends the drag, or moving the pointer before the release would bring the old width back
            e.Pointer.Capture(null);
            resetWidth();
            ApplyWidths();
        };
    }

    private void OnPanePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.IsVisibleProperty)
            ApplyWidths();
    }

    private void ApplyWidths()
    {
        var available = _grid.Bounds.Width > 0 ? _grid.Bounds.Width : double.PositiveInfinity;
        _applied = SidePanelFitter.Fit(available,
            _structurePane.IsVisible ? StructureWidth : null,
            _inspectorPane.IsVisible ? InspectorWidth : null);
        SetColumn(_structureColumn, _applied.Structure, _structurePane.IsVisible);
        SetColumn(_inspectorColumn, _applied.Inspector, _inspectorPane.IsVisible);
    }

    private static void SetColumn(ColumnDefinition column, double width, bool isVisible)
    {
        column.MinWidth = isVisible ? SidePanelFitter.MinPanelWidth : 0;
        column.Width = new GridLength(width);
    }

    private void OnGripKeyDown(object? sender, KeyEventArgs e)
    {
        // A drag can still be cancelled
        if (!_isDragging)
            KeepMovedWidths();
    }

    private void KeepMovedWidths()
    {
        var current = new SidePanelWidths(_structureColumn.Width.Value, _inspectorColumn.Width.Value);
        // GridSplitter rounds the widths to whole pixels even when a drag moves nothing
        if (Math.Abs(current.Structure - _applied.Structure) <= RoundingTolerance &&
            Math.Abs(current.Inspector - _applied.Inspector) <= RoundingTolerance)
            return;

        if (_structurePane.IsVisible)
            StructureWidth = current.Structure;
        if (_inspectorPane.IsVisible)
            InspectorWidth = current.Inspector;
        ApplyWidths();
    }

    private void OnGripGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (e.NavigationMethod != NavigationMethod.Pointer) return;

        _gripTookFocus = true;
        _previousFocus = e.OldFocusedElement;
    }

    private void ReturnFocus()
    {
        if (!_gripTookFocus) return;

        _gripTookFocus = false;
        if (_previousFocus?.Focus() != true)
            _editor.Focus();
        _previousFocus = null;
    }
}
