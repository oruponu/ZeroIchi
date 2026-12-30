namespace ZeroIchi.Models;

public static class BytesPerLineSetting
{
    public const int Default = 16;

    public static int Normalize(int value) => value is 8 or 16 or 32 ? value : Default;
}
