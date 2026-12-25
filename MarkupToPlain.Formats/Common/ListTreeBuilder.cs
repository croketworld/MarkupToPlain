using System.Collections.Generic;
using MarkupToPlain.Core.Documents.Blocks;

namespace MarkupToPlain.Formats.Common;

/// <summary>Turns a flat run of list entries with a depth into nested lists.</summary>
internal sealed class ListTreeBuilder
{
    private readonly List<Entry> _entries = [];

    public bool HasItems => _entries.Count > 0;

    public void Add(int level, bool ordered, List<BlockNode> blocks, bool? isChecked = null, int start = 1) =>
        _entries.Add(new Entry(level, ordered, blocks, isChecked, start));

    /// <summary>Attaches a block to the last entry, for paragraphs that continue an item.</summary>
    public void AppendToLast(IEnumerable<BlockNode> blocks) => _entries[^1].Blocks.AddRange(blocks);

    public void Flush(List<BlockNode> output)
    {
        var index = 0;
        while (index < _entries.Count)
        {
            output.Add(BuildList(ref index));
        }

        _entries.Clear();
    }

    private ListNode BuildList(ref int index)
    {
        var first = _entries[index];
        var items = new List<ListItemNode>();
        while (index < _entries.Count && _entries[index].Level >= first.Level)
        {
            var entry = _entries[index];
            if (entry.Level == first.Level && entry.Ordered != first.Ordered)
            {
                break;
            }

            index++;
            while (index < _entries.Count && _entries[index].Level > first.Level)
            {
                entry.Blocks.Add(BuildList(ref index));
            }

            items.Add(new ListItemNode(entry.Blocks, entry.IsChecked));
        }

        return new ListNode(first.Ordered, items, first.Start);
    }

    private sealed record Entry(int Level, bool Ordered, List<BlockNode> Blocks, bool? IsChecked, int Start);
}