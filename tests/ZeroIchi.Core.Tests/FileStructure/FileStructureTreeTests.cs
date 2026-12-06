using System.Globalization;
using ZeroIchi.Models.FileStructure;
using ZeroIchi.Tests.Ksy.Runtime;

namespace ZeroIchi.Tests.FileStructure;

public sealed class FileStructureTreeTests
{
    private static FileStructureNodeInfo Info(string name, params FileStructureNodeInfo[] children) =>
        new() { Name = name, Offset = 0, Length = 0, Children = children };

    [Fact]
    public void From_KeepsTheChildrenOrderAndProperties()
    {
        var tree = FileStructureTree.From(new FileStructureNodeInfo
        {
            Name = "root",
            Offset = 0,
            Length = 4,
            Children =
            [
                new FileStructureNodeInfo
                {
                    Name = "a", FieldId = "a", Offset = 0, Length = 2, ValueKind = ValueKind.Numeric, Description = "5",
                },
                Info("b", Info("c")),
            ],
        });

        var root = tree.Root;
        Assert.Equal("a,b", string.Join(",", root.Children.Select(c => c.Name)));
        var a = root.Children[0];
        Assert.Equal(("a", 0L, 2L, ValueKind.Numeric, "5", true, false), (a.FieldId, a.Offset, a.Length, a.ValueKind, a.Description, a.HasRange, a.HasChildren));
        var c = root.Children[1].Children[0];
        Assert.Equal(("c", false), (c.Name, c.HasChildren));
        Assert.Equal(4, tree.Count);
        Assert.Same(tree, c.Tree);
    }

    [Fact]
    public void Nodes_AreEqualWhenTheyPointAtTheSameRow()
    {
        var tree = FileStructureTree.From(Info("root", Info("a"), Info("b")));

        Assert.True(tree.Root.Children[0] == tree.Root.Children[0]);
        Assert.True(tree.Root.Children[0] != tree.Root.Children[1]);
        Assert.NotEqual(FileStructureTree.From(Info("root", Info("a"))).Root.Children[0], tree.Root.Children[0]);
    }

    [Fact]
    public void Children_OfEveryNodeAreContiguousAfterBuild()
    {
        var info = Info("root",
            Info("a", Info("a1", Info("a1x"), Info("a1y")), Info("a2")),
            Info("b"),
            Info("c", Info("c1"), Info("c2", Info("c2x"))));

        var tree = FileStructureTree.From(info);

        Assert.Equal(Describe(info), Describe(tree.Root));
    }

    [Fact]
    public void From_ThrowsWhenCancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => FileStructureTree.From(Info("root", Info("a")), cts.Token));
    }

    [Fact]
    public void Name_OfARepeatElementIncludesItsIndex()
    {
        var root = KsyTestRunner.Parse("""
            meta:
              id: x
            seq:
              - id: items
                type: u1
                repeat: expr
                repeat-expr: 3
            """, [1, 2, 3]);
        var items = KsyTestRunner.Node(root, "items");
        var culture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");

            Assert.Equal("items[0],items[1],items[2]", KsyTestRunner.Names(items));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void Children_IndexOutsideTheRangeThrows()
    {
        var children = FileStructureTree.From(Info("root", Info("a"))).Root.Children;

        Assert.Throws<ArgumentOutOfRangeException>(() => children[1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => children[-1]);
    }

    [Fact]
    public void Description_KeepsEmptyAndNonAsciiText()
    {
        string[] texts = ["", "日本語", "😀 a"];

        Assert.Equal(texts, Descriptions(texts));
    }

    [Fact]
    public void Description_KeepsTextAcrossChunks()
    {
        var texts = Enumerable.Range(0, 2000).Select(i => new string((char)('a' + i % 26), 100)).ToArray();

        Assert.Equal(texts, Descriptions(texts));
    }

    [Fact]
    public void Description_KeepsTextLongerThanAChunk()
    {
        string[] texts = ["before", new string('x', 70_000), "after"];

        Assert.Equal(texts, Descriptions(texts));
    }

    private static string[] Descriptions(string[] texts)
    {
        var root = FileStructureTree.From(Info("root",
            texts.Select((text, i) => new FileStructureNodeInfo { Name = $"n{i}", Offset = 0, Length = 0, Description = text }).ToArray())).Root;
        return root.Children.Select(child => child.Description).ToArray();
    }

    private static string Describe(FileStructureNodeInfo node) =>
        node.Children.Count == 0 ? node.Name : $"{node.Name}({string.Join(",", node.Children.Select(Describe))})";

    private static string Describe(FileStructureNode node)
    {
        var children = new List<string>();
        foreach (var child in node.Children) children.Add(Describe(child));
        return children.Count == 0 ? node.Name : $"{node.Name}({string.Join(",", children)})";
    }
}
