using Avalonia;
using Avalonia.Controls;
using System;

namespace ZeroIchi.Controls;

// Lays out four text blocks: the name, the detail, the value and the incomplete mark
public sealed class StructureRowPanel : Panel
{
    private const double MinValueWidth = 48;

    // Shrinks the detail first, then the value down to its minimum or half of the width, then the name
    public static (double Name, double Detail, double Value) Fit(double available, double name, double detail, double value)
    {
        available = Math.Max(0, available);
        var fittedValue = Math.Min(value, Math.Max(available - name, Math.Min(MinValueWidth, available / 2)));
        var fittedName = Math.Clamp(available - fittedValue, 0, name);
        var fittedDetail = Math.Clamp(available - fittedValue - fittedName, 0, detail);
        return (fittedName, fittedDetail, fittedValue);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children) child.Measure(Size.Infinity);

        var widths = Widths(availableSize.Width);
        for (var i = 0; i < Children.Count; i++)
        {
            if (widths[i] < Children[i].DesiredSize.Width) Children[i].Measure(new Size(widths[i], availableSize.Height));
        }

        var total = widths[0] + widths[1] + widths[2] + widths[3];
        return new Size(Math.Min(total, availableSize.Width), Children[0].DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var widths = Widths(finalSize.Width);
        var value = finalSize.Width - widths[3] - widths[2];
        var baseline = (finalSize.Height - Children[0].DesiredSize.Height) / 2 + Baseline(0);
        Arrange(0, 0, widths[0]);
        Arrange(1, widths[0], widths[1]);
        Arrange(2, value, widths[2]);
        Arrange(3, finalSize.Width - widths[3], widths[3]);
        return finalSize;

        double Baseline(int index) => ((TextBlock)Children[index]).TextLayout.Baseline;

        void Arrange(int index, double x, double width) =>
            Children[index].Arrange(new Rect(x, baseline - Baseline(index), width, Children[index].DesiredSize.Height));
    }

    private double[] Widths(double available)
    {
        var mark = Children[3].DesiredSize.Width;
        var (name, detail, value) = Fit(available - mark, Children[0].DesiredSize.Width, Children[1].DesiredSize.Width,
            Children[2].DesiredSize.Width);
        return [name, detail, value, mark];
    }
}
