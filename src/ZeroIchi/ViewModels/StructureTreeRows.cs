using System.Collections.Generic;
using System.Linq;
using ZeroIchi.Models.FileStructure;

namespace ZeroIchi.ViewModels;

internal readonly record struct StructureTreeRow(FileStructureNode Node, string Key, string? OmittedListKey);

internal static class StructureTreeRows
{
    public const int MaxInlinedElements = 1000;
    public const int InitialRowLimit = 50;

    public static List<StructureTreeRow> Children(FileStructureNode parent, string parentKey)
    {
        var rows = new List<StructureTreeRow>(parent.Children.Count);
        foreach (var child in parent.Children)
        {
            var key = ChildKey(parentKey, child);
            if (IsOmitted(child))
            {
                foreach (var element in child.Children)
                    rows.Add(new StructureTreeRow(element, ChildKey(key, element), key));
            }
            else
            {
                rows.Add(new StructureTreeRow(child, key, null));
            }
        }
        return rows;
    }

    public static HashSet<string> InitialExpansion(FileStructureNode root)
    {
        var expanded = new HashSet<string>();
        var level = Children(root, "");
        var total = level.Count;
        while (level.Count > 0)
        {
            var next = new List<StructureTreeRow>();
            foreach (var row in level)
            {
                // Every child takes at least one row, so a long list does not need to be built
                if (total + next.Count + row.Node.Children.Count > InitialRowLimit) return expanded;
                next.AddRange(Children(row.Node, row.Key));
            }
            total += next.Count;
            if (total > InitialRowLimit) return expanded;

            expanded.UnionWith(level.Where(r => r.Node.HasChildren).Select(r => r.Key));
            level = next;
        }
        return expanded;
    }

    private static bool IsOmitted(FileStructureNode node) =>
        node is { IsHeadingList: true, Error: null, Children.Count: > 0 and <= MaxInlinedElements }
        && node.Children.Any(e => e.Heading is not null);

    private static string ChildKey(string parentKey, FileStructureNode child) => parentKey + "/" + child.Name;
}
