namespace ZeroIchi.Models.Text;

public enum TextCellKind : byte
{
    Dot,
    Single,
    Lead,
    Continuation,
}

// Index is this byte's position in the character (0 for Lead)
public readonly record struct TextCell(TextCellKind Kind, int CodePoint, byte Length, byte Index);
