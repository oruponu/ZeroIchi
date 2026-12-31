using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;

namespace ZeroIchi.Models.FileStructure;

public readonly struct FileStructureNode : IEquatable<FileStructureNode>
{
    private readonly int _index;

    internal FileStructureNode(FileStructureTree tree, int index)
    {
        Tree = tree;
        _index = index;
    }

    public FileStructureTree Tree { get; }

    public string Name => Row.ElementIndex == FileStructureRow.NoElement
        ? Row.Name
        : string.Create(CultureInfo.InvariantCulture, $"{Row.Name}[{Row.ElementIndex}]");
    public string? FieldId => Row.FieldId;
    public long Offset => Row.Offset;
    public long Length => Row.Length;
    public string Description => Row.DescriptionKind switch
    {
        DescriptionKind.Integer => NumberText.Integer(Row.Number),
        DescriptionKind.Float => NumberText.Float(BitConverter.Int64BitsToDouble(Row.Number)),
        DescriptionKind.Boolean => NumberText.Boolean(Row.Number != 0),
        DescriptionKind.Enum => NumberText.Enum(Row.Number, Row.EnumName),
        DescriptionKind.FourCc => NumberText.FourCc((uint)Row.Number, Row.EnumName),
        _ => Tree.Text(Row),
    };
    public string? Heading =>
        Row.HeadingLength == 0 ? null : Tree.Text(Row).Substring(Row.HeadingStart, Row.HeadingLength);
    public string Detail => Row.HeadingLength == 0
        ? Description.Trim()
        : Description[(Row.HeadingStart + Row.HeadingLength)..].TrimStart(' ', ':', ',').TrimEnd();
    public ValueKind ValueKind => Row.ValueKind;
    public FileStructureNodeList Children => new(Tree, Row.FirstChild, Row.ChildCount);
    public bool HasRange => Row.HasRange;
    public FileStructureError? Error => Row.Error;
    public bool IsIncomplete => Row.IsIncomplete;
    public bool IsUnparsed => Row.IsUnparsed;
    // The only list of its parent type whose elements can have a heading
    public bool IsHeadingList => Row.IsHeadingList;
    public bool HasChildren => Row.ChildCount > 0;

    private ref readonly FileStructureRow Row => ref Tree.Row(_index);

    public bool Equals(FileStructureNode other) => ReferenceEquals(Tree, other.Tree) && _index == other._index;

    public override bool Equals(object? obj) => obj is FileStructureNode other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Tree, _index);

    public static bool operator ==(FileStructureNode left, FileStructureNode right) => left.Equals(right);

    public static bool operator !=(FileStructureNode left, FileStructureNode right) => !left.Equals(right);
}

public readonly struct FileStructureNodeList : IReadOnlyList<FileStructureNode>
{
    private readonly FileStructureTree _tree;
    private readonly int _start;

    internal FileStructureNodeList(FileStructureTree tree, int start, int count)
    {
        _tree = tree;
        _start = start;
        Count = count;
    }

    public int Count { get; }

    public FileStructureNode this[int index] => (uint)index < (uint)Count
        ? new FileStructureNode(_tree, _start + index)
        : throw new ArgumentOutOfRangeException(nameof(index));

    public Enumerator GetEnumerator() => new(this);

    IEnumerator<FileStructureNode> IEnumerable<FileStructureNode>.GetEnumerator() => GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public struct Enumerator : IEnumerator<FileStructureNode>
    {
        private readonly FileStructureNodeList _list;
        private int _index;

        internal Enumerator(FileStructureNodeList list)
        {
            _list = list;
            _index = -1;
        }

        public readonly FileStructureNode Current => new(_list._tree, _list._start + _index);

        readonly object IEnumerator.Current => Current;

        public bool MoveNext() => ++_index < _list.Count;

        public void Reset() => _index = -1;

        public readonly void Dispose()
        {
        }
    }
}
