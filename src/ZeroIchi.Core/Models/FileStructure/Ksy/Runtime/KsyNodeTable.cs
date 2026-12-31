using ZeroIchi.Models.FileStructure.Ksy.Expressions;

namespace ZeroIchi.Models.FileStructure.Ksy.Runtime;

internal sealed class KsyNodeTable
{
    public const int None = -1;

    // Rows hold references, so their chunks stay below the large object heap, where an array is old as soon as it is allocated
    private readonly ChunkedList<KsyNodeRow> _rows = new(256, 256);
    private readonly ChunkedList<int> _instances = new(64);

    public int Count { get; private set; }

    public int Add(string name, int elementIndex, string? fieldId, KsStream? stream, long start)
    {
        var node = _rows.Allocate(1);
        _rows[node] = new KsyNodeRow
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
        Count++;
        return node;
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
        _rows[node].InstanceCount = count;
        if (count == 0) return;
        var start = _instances.Allocate(count);
        _instances.AsSpan(start, count).Fill(None);
        _rows[node].InstanceStart = start;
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
    public bool IsHeadingList;
    public bool IsText;
    public FileStructureError? Error;
    public bool IsIncomplete;
    public (string Text, ValueKind Kind)? FixedDescription;
    public int FirstChild;
    public int LastChild;
    public int NextSibling;
    public int InstanceStart;
    public int InstanceCount;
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
