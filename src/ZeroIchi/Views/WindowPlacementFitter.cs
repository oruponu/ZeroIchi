using Avalonia;
using System;
using System.Collections.Generic;
using System.Linq;
using ZeroIchi.Models;

namespace ZeroIchi.Views;

public readonly record struct ScreenArea(PixelRect WorkingArea, double Scaling, bool IsPrimary);

public readonly record struct FittedPlacement(PixelPoint? Position, double Width, double Height);

public static class WindowPlacementFitter
{
    private const double TitleBarHeight = 32;
    private const double MinVisibleTitleBarWidth = 100;

    public static FittedPlacement Fit(WindowPlacement placement, IReadOnlyList<ScreenArea> screens)
    {
        if (screens.Count == 0)
            return new FittedPlacement(new PixelPoint(placement.X, placement.Y), placement.Width, placement.Height);

        ScreenArea? target = null;
        var largestVisibleArea = 0L;
        foreach (var screen in screens)
        {
            if (VisibleTitleBar(placement, screen) is { } visible && (long)visible.Width * visible.Height > largestVisibleArea)
            {
                target = screen;
                largestVisibleArea = (long)visible.Width * visible.Height;
            }
        }

        return target is { } found
            ? Shrink(new PixelPoint(placement.X, placement.Y), placement, found)
            : Shrink(null, placement, screens.FirstOrDefault(screen => screen.IsPrimary, screens[0]));
    }

    private static PixelRect? VisibleTitleBar(WindowPlacement placement, ScreenArea screen)
    {
        var titleBar = new PixelRect(
            placement.X, placement.Y,
            (int)Math.Ceiling(placement.Width * screen.Scaling), (int)Math.Ceiling(TitleBarHeight * screen.Scaling));
        var visible = titleBar.Intersect(screen.WorkingArea);
        var minWidth = Math.Min(titleBar.Width, MinVisibleTitleBarWidth * screen.Scaling);
        return visible.Width >= minWidth && visible.Height * 2 >= titleBar.Height ? visible : null;
    }

    private static FittedPlacement Shrink(PixelPoint? position, WindowPlacement placement, ScreenArea screen) =>
        new(position,
            Math.Min(placement.Width, screen.WorkingArea.Width / screen.Scaling),
            Math.Min(placement.Height, screen.WorkingArea.Height / screen.Scaling));
}
