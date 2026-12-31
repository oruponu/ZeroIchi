namespace ZeroIchi.Models;

public sealed record WindowPlacement(int X, int Y, double Width, double Height, bool IsMaximized,
    double? StructureWidth = null, double? InspectorWidth = null, double? EditorFontSize = null);
