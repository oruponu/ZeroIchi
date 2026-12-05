using ZeroIchi.Models.FileStructure.Ksy.Runtime;

namespace ZeroIchi.Tests.Ksy.Runtime;

public sealed class KsyNodeTableTests
{
    private static List<string> Names(KsyNodeTable table, int node)
    {
        var names = new List<string>();
        foreach (var child in table.Children(node)) names.Add(table.Row(child).DisplayName);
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
    public void DisplayName_AddsTheIndexOfARepeatElement()
    {
        var table = new KsyNodeTable();

        Assert.Equal("items[2]", table.Row(table.Add("items", 2, "items", null, 0)).DisplayName);
        Assert.Equal("a", table.Row(table.Add("a", KsyNodeTable.None, "a", null, 0)).DisplayName);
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
}
