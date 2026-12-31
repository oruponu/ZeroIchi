using System;

namespace ZeroIchi.Models;

public static class EditorFontSize
{
    public const double Default = 13;
    public const double Min = 8;
    public const double Max = 32;

    public static double Normalize(double? value) =>
        value is >= Min and <= Max ? Math.Round(value.Value) : Default;

    public static double Change(double current, int steps) => Math.Clamp(current + steps, Min, Max);
}
