using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace ZeroIchi.Models.FileStructure;

public sealed class FileStructureTree
{
    private readonly FileStructureRow[] _rows;

    internal FileStructureTree(FileStructureRow[] rows) => _rows = rows;

    public FileStructureNode Root => new(this, 0);

    public int Count => _rows.Length;

    internal ref readonly FileStructureRow Row(int index) => ref _rows[index];

    public static FileStructureTree From(FileStructureNodeInfo root, CancellationToken cancellationToken = default)
    {
        var builder = new FileStructureTreeBuilder(RowOf(root));
        var pending = new Stack<(int Node, FileStructureNodeInfo Info)>();
        pending.Push((0, root));
        while (pending.TryPop(out var item))
        {
            foreach (var child in item.Info.Children)
                pending.Push((builder.Add(item.Node, RowOf(child)), child));
        }
        return builder.Build(cancellationToken);
    }

    private static FileStructureRow RowOf(FileStructureNodeInfo info) => new()
    {
        Name = info.Name,
        ElementIndex = FileStructureRow.NoElement,
        FieldId = info.FieldId,
        Offset = info.Offset,
        Length = info.Length,
        Description = info.Description,
        ValueKind = info.ValueKind,
        HasRange = info.HasRange,
        Error = info.Error,
        IsIncomplete = info.IsIncomplete,
        IsUnparsed = info.IsUnparsed,
    };
}

internal struct FileStructureRow
{
    public const int NoElement = -1;

    public string Name;
    public int ElementIndex;
    public string? FieldId;
    public long Offset;
    public long Length;
    // The text, or the name of an enum value
    public string? Description;
    public DescriptionKind DescriptionKind;
    // The integer, enum or boolean value, or the bits of the float
    public long Number;
    public ValueKind ValueKind;
    public bool HasRange;
    public bool IsIncomplete;
    public bool IsUnparsed;
    public FileStructureError? Error;
    public int FirstChild;
    public int ChildCount;
}

internal enum DescriptionKind : byte
{
    Text,
    Integer,
    Float,
    Boolean,
    Enum,
}

internal static class NumberText
{
    public static string Integer(Int128 value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Float(double value) => value.ToString("G", CultureInfo.InvariantCulture);

    public static string Boolean(bool value) => value ? "true" : "false";

    public static string Enum(Int128 value, string? name) => name is null ? Integer(value) : $"{Integer(value)} ({name})";
}

internal sealed class FileStructureTreeBuilder
{
    private const int None = -1;

    private FileStructureRow[] _rows;
    private (int First, int Last, int Next)[] _links;
    private int _count;

    public FileStructureTreeBuilder(in FileStructureRow root, int capacity = 256)
    {
        _rows = new FileStructureRow[Math.Max(capacity, 1)];
        _links = new (int, int, int)[_rows.Length];
        Append(root);
    }

    public int Add(int parent, in FileStructureRow row)
    {
        var node = Append(row);
        ref var links = ref _links[parent];
        if (links.Last == None) links.First = node;
        else _links[links.Last].Next = node;
        links.Last = node;
        return node;
    }

    // Lays the rows out breadth-first so that the children of every node are contiguous
    public FileStructureTree Build(CancellationToken cancellationToken)
    {
        var rows = new FileStructureRow[_count];
        var source = new int[_count];
        rows[0] = _rows[0];
        var next = 1;
        for (var i = 0; i < next; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows[i].FirstChild = next;
            for (var child = _links[source[i]].First; child != None; child = _links[child].Next)
            {
                source[next] = child;
                rows[next++] = _rows[child];
            }
            rows[i].ChildCount = next - rows[i].FirstChild;
        }
        return new FileStructureTree(rows);
    }

    private int Append(in FileStructureRow row)
    {
        if (_count == _rows.Length)
        {
            Array.Resize(ref _rows, _rows.Length * 2);
            Array.Resize(ref _links, _links.Length * 2);
        }
        _rows[_count] = row;
        _links[_count] = (None, None, None);
        return _count++;
    }
}
