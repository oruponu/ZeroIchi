using Avalonia.Media;
using System.Globalization;
using System.Text;
using ZeroIchi.Localization;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.FileStructure;
using ZeroIchi.Models.FileStructure.Ksy.Model;
using ZeroIchi.Models.FileStructure.Ksy.Runtime;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Tests.ViewModels;

[Collection(HeadlessTestApp.Collection)]
public sealed class StructureTreeItemTests
{
    private static FileStructureNode Node(FileStructureNodeInfo info) => FileStructureTree.From(info).Root;

    private static StructureTreeItem Item(string description = "", string? error = null, bool hasRange = true,
        bool isIncomplete = false) =>
        new(Node(new FileStructureNodeInfo
        {
            Name = "n",
            Offset = 0,
            Length = hasRange ? 1 : 0,
            Description = description,
            ValueKind = ValueKind.Numeric,
            Error = error is null ? null : FileStructureError.Other(error),
            HasRange = hasRange,
            IsIncomplete = isIncomplete,
        }), 0);

    [Fact]
    public void Description_FollowsTheValueWithTheError()
    {
        Assert.Equal("5", Item("5").Description);
        Assert.Equal("5  Validation failed: expected 1, got 5", Item("5", "Validation failed: expected 1, got 5").Description);
        Assert.Equal("Unexpected end of stream", Item("", "Unexpected end of stream").Description);
    }

    [Fact]
    public void Description_ShowsTheErrorInJapanese()
    {
        var item = new StructureTreeItem(Node(new FileStructureNodeInfo
        {
            Name = "n",
            Offset = 0,
            Length = 0,
            Error = FileStructureError.EndOfData(1, false, 4, 2, "Unexpected end of stream"),
        }), 0);

        Assert.Equal("データ不足: 位置 0x1 で 4 バイト必要 (残り 2 バイト)", item.Description);
    }

    [Fact]
    public void Description_MarksIncompleteNodes()
    {
        Assert.Equal("5 (未完了)", Item("5", isIncomplete: true).Description);
        Assert.Equal("(未完了)", Item(isIncomplete: true).Description);
        Assert.Equal("(未完了)  broken", Item(error: "broken", isIncomplete: true).Description);
    }

    [Fact]
    public void UnparsedNode_ShowsItsReasonInTheDefaultColor()
    {
        var item = new StructureTreeItem(Node(new FileStructureNodeInfo
        {
            Name = "",
            Offset = 3,
            Length = 5,
            IsUnparsed = true,
            Error = FileStructureError.Limit(FileStructureErrorKind.NodeBudget, 50, "Node budget exceeded"),
        }), 0);

        Assert.Equal(("未解析", "ノード数の上限 (50) に到達"), (item.Name, item.Description));
        Assert.Equal(Color.Parse("#808080"), Assert.IsAssignableFrom<ISolidColorBrush>(item.DescriptionForeground).Color);
    }

    [Fact]
    public void DescriptionForeground_IsRedWhenThereIsAnError()
    {
        var normal = Assert.IsAssignableFrom<ISolidColorBrush>(Item("5").DescriptionForeground);
        var error = Assert.IsAssignableFrom<ISolidColorBrush>(Item("5", "broken").DescriptionForeground);

        Assert.Equal(Color.Parse("#B5CEA8"), normal.Color);
        Assert.Equal(Color.Parse("#F48771"), error.Color);
    }

    [Theory]
    [InlineData(ValueKind.None)]
    [InlineData(ValueKind.Numeric)]
    [InlineData(ValueKind.Ascii)]
    [InlineData(ValueKind.Bytes)]
    public void DescriptionForeground_IsImmutableSoAnyThreadCanRenderIt(ValueKind kind)
    {
        var item = new StructureTreeItem(Node(new FileStructureNodeInfo { Name = "n", Offset = 0, Length = 1, ValueKind = kind }), 0);

        Assert.IsAssignableFrom<IImmutableBrush>(item.DescriptionForeground);
        Assert.IsAssignableFrom<IImmutableBrush>(Item("5", "broken").DescriptionForeground);
    }

    [Fact]
    public void RefreshText_RaisesNameAndDescription()
    {
        var item = Item("5");
        var names = new List<string?>();
        item.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        item.RefreshText();

        Assert.Contains(nameof(StructureTreeItem.Name), names);
        Assert.Contains(nameof(StructureTreeItem.Description), names);
        Assert.Contains(nameof(StructureTreeItem.Detail), names);
        Assert.Contains(nameof(StructureTreeItem.Value), names);
        Assert.Contains(nameof(StructureTreeItem.IncompleteMark), names);
        Assert.Contains(nameof(StructureTreeItem.ToolTipText), names);
    }

    [Fact]
    public Task Texts_FollowTheCulture() => HeadlessTestApp.RunAsync(() =>
    {
        var unparsed = new StructureTreeItem(Node(new FileStructureNodeInfo
        {
            Name = "",
            Offset = 0,
            Length = 1,
            IsUnparsed = true,
        }), 0);
        var incompleteWithError = new StructureTreeItem(Node(new FileStructureNodeInfo
        {
            Name = "n",
            Offset = 0,
            Length = 0,
            IsIncomplete = true,
            Error = FileStructureError.EndOfData(1, false, 4, 2, "Unexpected end of stream"),
        }), 0);

        try
        {
            Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo("en-US"));

            Assert.Equal("Not parsed", unparsed.Name);
            Assert.StartsWith("(incomplete)  ", incompleteWithError.Description);
            Assert.Contains("Not enough data at offset 0x1:", incompleteWithError.Description);
        }
        finally
        {
            Localizer.Instance.SetCulture(CultureInfo.GetCultureInfo("ja"));
        }
        return Task.CompletedTask;
    });

    [Fact]
    public void FontStyle_IsItalicWithoutAFileRange()
    {
        Assert.Equal(FontStyle.Normal, Item("5").FontStyle);
        Assert.Equal(FontStyle.Italic, Item("5", hasRange: false).FontStyle);
    }

    private const string SixteenBytes = "00 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F";

    private static FileStructureNodeInfo Info(string description = "", ValueKind kind = ValueKind.None, long length = 1,
        bool hasRange = true, bool isIncomplete = false, string? error = null, bool hasChildren = false,
        bool isUnparsed = false) => new()
        {
            Name = "n",
            Offset = 0,
            Length = length,
            Description = description,
            ValueKind = kind,
            HasRange = hasRange,
            IsIncomplete = isIncomplete,
            IsUnparsed = isUnparsed,
            Error = error is null ? null : FileStructureError.Other(error),
            Children = hasChildren ? [new FileStructureNodeInfo { Name = "c", Offset = 0, Length = 1 }] : [],
        };

    public static TheoryData<string, StructureNodeIcon, string, string, string> Rows => new()
    {
        { "group", StructureNodeIcon.Group, "x y", "172.3 KB", "" },
        { "group without a range", StructureNodeIcon.Group, "", "", "" },
        { "empty group", StructureNodeIcon.Group, "", "0 B", "" },
        { "text", StructureNodeIcon.Text, "", "RIFF", "" },
        { "incomplete number", StructureNodeIcon.Number, "", "16", "(未完了)" },
        { "short bytes", StructureNodeIcon.Bytes, "", SixteenBytes, "" },
        { "long bytes", StructureNodeIcon.Bytes, "", "172.3 KB", "" },
        { "computed", StructureNodeIcon.None, "", "true", "" },
        { "number with an error", StructureNodeIcon.Number, "", "5  broken", "" },
        { "group with an error", StructureNodeIcon.Group, "x y", "broken", "" },
        { "unparsed", StructureNodeIcon.None, "", "broken", "" },
    };

    private static FileStructureNodeInfo RowInfo(string row) => row switch
    {
        "group" => Info(" x y ", length: 176408, hasChildren: true),
        "group without a range" => Info(length: 0, hasRange: false, hasChildren: true),
        "empty group" => Info(length: 0),
        "text" => Info("RIFF", ValueKind.Ascii),
        "incomplete number" => Info("16", ValueKind.Numeric, isIncomplete: true),
        "short bytes" => Info(SixteenBytes, ValueKind.Bytes, 16),
        "long bytes" => Info(SixteenBytes + " ...", ValueKind.Bytes, 176400),
        "computed" => Info("true", length: 0, hasRange: false),
        "number with an error" => Info("5", ValueKind.Numeric, error: "broken"),
        "group with an error" => Info("x y", length: 9, hasChildren: true, error: "broken"),
        "unparsed" => Info(error: "broken", isUnparsed: true),
        _ => throw new ArgumentOutOfRangeException(nameof(row)),
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void Row_ShowsTheNodeByItsKind(string row, StructureNodeIcon icon, string detail, string value, string mark)
    {
        var item = new StructureTreeItem(Node(RowInfo(row)), 0);

        Assert.Equal((icon, detail, value, mark), (item.Icon, item.Detail, item.Value, item.IncompleteMark));
    }

    [Theory]
    [InlineData("group", "#B49AE0")]
    [InlineData("group with an error", "#B49AE0")]
    [InlineData("text", "#CE9178")]
    [InlineData("incomplete number", "#B5CEA8")]
    [InlineData("long bytes", "#808080")]
    public void IconForeground_FollowsTheKind(string row, string color)
    {
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(new StructureTreeItem(Node(RowInfo(row)), 0).IconForeground);

        Assert.Equal(Color.Parse(color), brush.Color);
        Assert.IsAssignableFrom<IImmutableBrush>(brush);
    }

    private static StructureTreeItem Parsed(string yaml, byte[] data, string name)
    {
        var root = KsyInterpreter.Parse(KsyModelBuilder.Parse(yaml).Format!, new ArrayByteBuffer(data));
        var row = StructureTreeRows.Children(root, "").Single(r => r.Node.Name == name);
        return new StructureTreeItem(row.Node, 0);
    }

    [Fact]
    public void ToolTipText_ShowsTheOriginalNameAndTheRange()
    {
        const string yaml = """
            meta:
              id: t
              encoding: ASCII
            seq:
              - id: head
                size: 12
              - id: chunks
                type: chunk
                repeat: eos
              - id: tail
                size-eos: true
            instances:
              answer:
                value: 42
            types:
              chunk:
                -webide-representation: '{id}'
                seq:
                  - id: id
                    type: str
                    size: 4
                  - id: data
                    size: 20
            """;
        byte[] data = [.. new byte[12], .. Encoding.ASCII.GetBytes("fmt "), .. new byte[20]];

        var chunk = Parsed(yaml, data, "chunks[0]");
        Assert.Equal("fmt", chunk.Name);
        Assert.Equal(["chunks[0]  fmt", "オフセット 0x0000000C  サイズ 24 B"], chunk.ToolTipText.Split('\n'));
        Assert.Equal("answer  42", Parsed(yaml, data, "answer").ToolTipText);
    }

    [Fact]
    public void ToolTipText_ShowsTheBytesReplacedByTheSize()
    {
        var item = new StructureTreeItem(Node(RowInfo("long bytes")), 0);

        Assert.Equal([$"n  {SixteenBytes} ...", "オフセット 0x00000000  サイズ 172.3 KB"], item.ToolTipText.Split('\n'));
    }

    [Theory]
    [InlineData("a\r\nb\nc")]
    [InlineData("a\vb\fc")]
    [InlineData("a\u2028b\u2029c")]
    public void Row_ShowsLineBreaksAsSpaces(string text)
    {
        var value = new StructureTreeItem(Node(Info(text, ValueKind.Ascii)), 0);
        var detail = new StructureTreeItem(Node(Info(text, hasChildren: true)), 0);

        Assert.Equal(("a b c", "a b c"), (value.Value, detail.Detail));
        Assert.StartsWith($"n  {text}\n", value.ToolTipText);
    }
}
