using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Views;

public static class StructureIconConverters
{
    public static FuncValueConverter<StructureNodeIcon, Geometry?> ToGeometry { get; } =
        new(icon => icon != StructureNodeIcon.None
            && Application.Current is { } app && app.TryGetResource($"IconStructure{icon}", null, out var geometry)
                ? geometry as Geometry
                : null);
}
