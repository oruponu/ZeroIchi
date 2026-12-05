using System;
using System.Globalization;
using ZeroIchi.Models.FileStructure.Ksy.Expressions;

namespace ZeroIchi.Models.FileStructure.Ksy.Runtime;

// Rows can move when the table grows, so callers must not hold a ref to a row across a call that adds rows
internal sealed class KsyNodeTable
{
    public const int None = -1;

    private KsyNodeRow[] _rows = new KsyNodeRow[256];
    private int[] _instances = new int[64];
    private int _instanceCount;

    public int Count { get; private set; }

    public int Add(string name, int elementIndex, string? fieldId, KsStream? stream, long start)
    {
        if (Count == _rows.Length) Array.Resize(ref _rows, _rows.Length * 2);
        _rows[Count] = new KsyNodeRow
        {
            Name = name,
            ElementIndex = elementIndex,
            FieldId = fieldId,
            Stream = stream,
            Start = start,
            FirstChild = None,
            LastChild = None,
            NextSibling = None,
        };
        return Count++;
    }

    public ref KsyNodeRow Row(int node) => ref _rows[node];

    public void Attach(KsyNodeSlot slot, int node)
    {
        if (slot.Instance != None)
        {
            _instances[_rows[slot.Parent].InstanceStart + slot.Instance] = node;
            return;
        }

        ref var parent = ref _rows[slot.Parent];
        if (parent.LastChild == None) parent.FirstChild = node;
        else _rows[parent.LastChild].NextSibling = node;
        parent.LastChild = node;
    }

    public void ReserveInstances(int node, int count)
    {
        if (_instanceCount + count > _instances.Length)
            Array.Resize(ref _instances, Math.Max(_instances.Length * 2, _instanceCount + count));
        Array.Fill(_instances, None, _instanceCount, count);
        _rows[node].InstanceStart = _instanceCount;
        _rows[node].InstanceCount = count;
        _instanceCount += count;
    }

    public KsyNodeChildren Children(int node) => new(this, node);

    internal int Instance(int node, int index) => _instances[_rows[node].InstanceStart + index];
}

internal struct KsyNodeRow
{
    public string Name;
    public int ElementIndex;
    public string? FieldId;
    public KsStream? Stream;
    public long Start;
    public long? End;
    public KsValue Value;
    public bool IsContainer;
    public FileStructureError? Error;
    public bool IsIncomplete;
    public (string Text, ValueKind Kind)? FixedDescription;
    public int FirstChild;
    public int LastChild;
    public int NextSibling;
    public int InstanceStart;
    public int InstanceCount;

    public readonly string DisplayName => ElementIndex == KsyNodeTable.None
        ? Name
        : string.Create(CultureInfo.InvariantCulture, $"{Name}[{ElementIndex}]");
}

internal readonly record struct KsyNodeSlot(int Parent, int Instance)
{
    public static KsyNodeSlot ChildOf(int parent) => new(parent, KsyNodeTable.None);

    public static KsyNodeSlot InstanceOf(int node, int index) => new(node, index);
}

internal readonly struct KsyNodeChildren(KsyNodeTable table, int node)
{
    public Enumerator GetEnumerator() => new(table, node);

    public struct Enumerator(KsyNodeTable table, int node)
    {
        private int _next = table.Row(node).FirstChild;
        private int _instance = -1;

        public int Current { get; private set; }

        public bool MoveNext()
        {
            if (_next != KsyNodeTable.None)
            {
                Current = _next;
                _next = table.Row(Current).NextSibling;
                return true;
            }

            var count = table.Row(node).InstanceCount;
            while (++_instance < count)
            {
                var child = table.Instance(node, _instance);
                if (child == KsyNodeTable.None) continue;
                Current = child;
                return true;
            }
            return false;
        }
    }
}
