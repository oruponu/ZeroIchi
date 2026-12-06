using ZeroIchi.Models.FileStructure.Ksy.Runtime;

namespace ZeroIchi.Tests.Ksy.Runtime;

public sealed class KsyNodeTableTests
{
    private static List<string> Names(KsyNodeTable table, int node)
    {
        var names = new List<string>();
        foreach (var child in table.Children(node)) names.Add(table.Row(child).Name);
        return names;
    }

    [Fact]
    public void Children_ListsTheSeqInOrderThenTheInstancesInDeclarationOrder()
    {
        var table = new KsyNodeTable();
        var root = table.Add("root", KsyNodeTable.None, null, null, 0);
        table.ReserveInstances(root, 3);
        table.Attach(KsyNodeSlot.ChildOf(root), table.Add("a", KsyNodeTable.None, "a", null, 0));
        table.Attach(KsyNodeSlot.InstanceOf(root, 2), table.Add("x", KsyNodeTable.None, "x", null, 0));
        table.Attach(KsyNodeSlot.ChildOf(root), table.Add("b", KsyNodeTable.None, "b", null, 0));
        table.Attach(KsyNodeSlot.InstanceOf(root, 0), table.Add("y", KsyNodeTable.None, "y", null, 0));

        Assert.Equal(["a", "b", "y", "x"], Names(table, root));
    }

    [Fact]
    public void NewRow_HasNoEndAndNoChildren()
    {
        var table = new KsyNodeTable();
        var node = table.Add("a", KsyNodeTable.None, "a", null, 5);

        Assert.Null(table.Row(node).End);
        Assert.Equal(5, table.Row(node).Start);
        Assert.Empty(Names(table, node));
    }

    [Fact]
    public void Rows_KeepTheirValuesWhenTheTableGrows()
    {
        var table = new KsyNodeTable();
        var first = table.Add("first", KsyNodeTable.None, null, null, 0);
        table.Row(first).End = 7;
        for (var i = 0; i < 10_000; i++) table.Attach(KsyNodeSlot.ChildOf(first), table.Add("c", i, null, null, i));

        Assert.Equal(7, table.Row(first).End);
        Assert.Equal(10_001, table.Count);
        Assert.Equal(10_000, Names(table, first).Count);
    }

    [Fact]
    public void Rows_DoNotMoveWhenTheTableGrows()
    {
        var table = new KsyNodeTable();
        var first = table.Add("first", KsyNodeTable.None, null, null, 0);
        ref var row = ref table.Row(first);
        for (var i = 0; i < 10_000; i++) table.Add("c", i, null, null, i);

        row.End = 9;

        Assert.Equal(9, table.Row(first).End);
    }

    [Fact]
    public void ReserveInstances_WithNoInstancesListsOnlyTheChildren()
    {
        var table = new KsyNodeTable();
        var node = table.Add("node", KsyNodeTable.None, null, null, 0);
        table.ReserveInstances(node, 0);
        table.Attach(KsyNodeSlot.ChildOf(node), table.Add("a", KsyNodeTable.None, "a", null, 0));

        Assert.Equal(["a"], Names(table, node));
    }

    [Fact]
    public void Instances_KeepTheirNodesAcrossChunks()
    {
        var table = new KsyNodeTable();
        var nodes = new int[40_000];
        var children = new int[nodes.Length];
        for (var i = 0; i < nodes.Length; i++)
        {
            nodes[i] = table.Add("n", i, null, null, 0);
            table.ReserveInstances(nodes[i], 1);
            children[i] = table.Add("x", KsyNodeTable.None, "x", null, 0);
            table.Attach(KsyNodeSlot.InstanceOf(nodes[i], 0), children[i]);
        }

        Assert.Equal(children[0], table.Instance(nodes[0], 0));
        Assert.Equal(children[^1], table.Instance(nodes[^1], 0));
    }
}
