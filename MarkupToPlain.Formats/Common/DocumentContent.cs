using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Common;

/// <summary>Prepares the content of a document for the formats that are written as text to be read.</summary>
internal static class DocumentContent
{
    /// <summary>Returns the blocks or, for data files such as JSON or YAML, the data as lists and tables.</summary>
    public static IReadOnlyList<BlockNode> GetBlocks(Document document) =>
        document.Blocks.Count > 0 || document.StructuredData is null ? document.Blocks : ToBlocks(document.StructuredData);

    /// <summary>Joins the consecutive pieces of text, which some readers divide, so that a mark is seen whole.</summary>
    public static List<InlineNode> JoinRuns(IReadOnlyList<InlineNode> inlines)
    {
        var output = new List<InlineNode>(inlines.Count);
        foreach (var inline in inlines)
        {
            if (inline is TextRunNode next && output is [.., TextRunNode previous])
            {
                output[^1] = new TextRunNode(previous.Text + next.Text);
            }
            else
            {
                output.Add(inline);
            }
        }

        return output;
    }

    /// <summary>Completes the rows of a table so that all have a cell in every column; merged cells leave empty ones.</summary>
    public static List<List<TableCellNode?>> ToGrid(TableNode table)
    {
        var grid = new List<List<TableCellNode?>>();
        var pending = new Dictionary<int, int>();
        foreach (var row in table.Rows)
        {
            var cells = new List<TableCellNode?>();
            foreach (var cell in row.Cells)
            {
                AddPending(cells, pending);
                for (var i = 0; i < cell.ColumnSpan; i++)
                {
                    if (cell.RowSpan > 1)
                    {
                        pending[cells.Count] = cell.RowSpan - 1;
                    }

                    cells.Add(i == 0 ? cell : null);
                }
            }

            AddPending(cells, pending);
            grid.Add(cells);
        }

        var width = grid.Count == 0 ? 0 : grid.Max(static r => r.Count);
        grid.ForEach(r => r.AddRange(Enumerable.Repeat<TableCellNode?>(null, width - r.Count)));
        return grid;
    }

    /// <summary>Whether the paragraphs of an item are only its text, so that the list needs no blank lines.</summary>
    public static bool IsTight(ListNode list) =>
        list.Items.All(static item => item.Children.Skip(1).All(static b => b is ListNode) &&
            (item.Children.Count == 0 || item.Children[0] is ParagraphNode or ListNode) &&
            item.Children.OfType<ListNode>().All(IsTight));

    private static void AddPending(List<TableCellNode?> cells, Dictionary<int, int> pending)
    {
        while (pending.TryGetValue(cells.Count, out var rows))
        {
            if (rows == 1)
            {
                pending.Remove(cells.Count);
            }
            else
            {
                pending[cells.Count] = rows - 1;
            }

            cells.Add(null);
        }
    }

    /// <summary>Shows data as lists of names and values, and the lists of equal records as tables.</summary>
    public static List<BlockNode> ToBlocks(StructuredValue value)
    {
        if (value.Kind == StructuredValueKind.Array && ToTable(value) is { } table)
        {
            return [table];
        }

        return value.Kind switch
        {
            StructuredValueKind.Mapping when value.ObjectEntries.Count > 0 => [new ListNode(false, value.ObjectEntries.Select(static e => ToItem(e.Key, e.Value)).ToArray())],
            StructuredValueKind.Array when value.ArrayItems.Count > 0 => [new ListNode(false, value.ArrayItems.Select(static i => new ListItemNode(ToBlocks(i))).ToArray())],
            StructuredValueKind.Mapping or StructuredValueKind.Array => [],
            _ => [Paragraph(value.RawScalar ?? string.Empty)]
        };
    }

    private static ListItemNode ToItem(string key, StructuredValue value)
    {
        InlineNode name = new StrongNode([new TextRunNode(key + ":")]);
        return IsScalar(value)
            ? new ListItemNode([new ParagraphNode([name, new TextRunNode(" " + value.RawScalar)])])
            : new ListItemNode([new ParagraphNode([name]), .. ToBlocks(value)]);
    }

    /// <summary>A list of records with the same simple fields is a table.</summary>
    private static TableNode? ToTable(StructuredValue value)
    {
        if (value.ArrayItems.Count < 2 || !value.ArrayItems.All(static i => i.Kind == StructuredValueKind.Mapping && i.ObjectEntries.Count > 0 && i.ObjectEntries.All(static e => IsScalar(e.Value))))
        {
            return null;
        }

        var names = value.ArrayItems[0].ObjectEntries.Select(static e => e.Key).ToArray();
        if (!value.ArrayItems.All(i => i.ObjectEntries.Select(static e => e.Key).SequenceEqual(names)))
        {
            return null;
        }

        var header = new TableRowNode(names.Select(static n => new TableCellNode([Paragraph(n)], isHeader: true)).ToArray(), isHeader: true);
        var rows = value.ArrayItems.Select(static i => new TableRowNode(i.ObjectEntries.Select(static e => new TableCellNode([Paragraph(e.Value.RawScalar ?? string.Empty)])).ToArray()));
        return new TableNode([header, .. rows]);
    }

    private static bool IsScalar(StructuredValue value) => value.Kind is not (StructuredValueKind.Mapping or StructuredValueKind.Array);

    private static ParagraphNode Paragraph(string text) => new([new TextRunNode(text)]);
}