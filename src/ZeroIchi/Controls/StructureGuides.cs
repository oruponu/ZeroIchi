using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using System;

namespace ZeroIchi.Controls;

public sealed class StructureGuides : Control
{
    private const double IndentWidth = 16;

    // Leaves room for the name and the value in deep rows
    private const int WideLevels = 4;
    private const double NarrowIndentWidth = 6;

    // The margin and the padding of a row above and below its content
    private const double RowGap = 2;

    private static readonly IBrush LineBrush = new ImmutableSolidColorBrush(Color.Parse("#1FFFFFFF"));

    public static readonly StyledProperty<int> DepthProperty = AvaloniaProperty.Register<StructureGuides, int>(nameof(Depth));

    static StructureGuides()
    {
        AffectsMeasure<StructureGuides>(DepthProperty);
        AffectsRender<StructureGuides>(DepthProperty);
    }

    public int Depth
    {
        get => GetValue(DepthProperty);
        set => SetValue(DepthProperty, value);
    }

    public static double Indent(int depth, double available) => Math.Min(Offset(depth), available / 2);

    protected override Size MeasureOverride(Size availableSize) => new(Indent(Depth, availableSize.Width), 0);

    public override void Render(DrawingContext context)
    {
        for (var i = 0; i < Depth && Offset(i) + NarrowIndentWidth <= Bounds.Width; i++)
            context.FillRectangle(LineBrush, new Rect(Offset(i) + IndentWidth / 2, -RowGap, 1, Bounds.Height + RowGap * 2));
    }

    private static double Offset(int level) =>
        Math.Min(level, WideLevels) * IndentWidth + Math.Max(0, level - WideLevels) * NarrowIndentWidth;
}
