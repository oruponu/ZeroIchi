using System;

namespace ZeroIchi.Views;

public readonly record struct SidePanelWidths(double Structure, double Inspector);

public static class SidePanelFitter
{
    public const double MinPanelWidth = 160;
    public const double MinEditorWidth = 200;
    public const double GripWidth = 6;

    public static SidePanelWidths Fit(double availableWidth, double? structureWidth, double? inspectorWidth)
    {
        var shortage = Occupied(structureWidth) + Occupied(inspectorWidth) + MinEditorWidth - availableWidth;
        var structure = Shrink(structureWidth, ref shortage);
        var inspector = Shrink(inspectorWidth, ref shortage);
        return new SidePanelWidths(structure, inspector);
    }

    private static double Occupied(double? panelWidth) => panelWidth is { } width ? width + GripWidth : 0;

    private static double Shrink(double? panelWidth, ref double shortage)
    {
        if (panelWidth is not { } width) return 0;

        var cut = Math.Max(0, Math.Min(shortage, width - MinPanelWidth));
        shortage -= cut;
        return width - cut;
    }
}
