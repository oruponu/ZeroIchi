using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace ZeroIchi.Controls;

public sealed class StructureGuides : Control
{
    private const double IndentWidth = 16;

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

    protected override Size MeasureOverride(Size availableSize) => new(Depth * IndentWidth, 0);

    public override void Render(DrawingContext context)
    {
        for (var i = 0; i < Depth; i++)
            context.FillRectangle(LineBrush, new Rect(i * IndentWidth + IndentWidth / 2, -RowGap, 1, Bounds.Height + RowGap * 2));
    }
}
