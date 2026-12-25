using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Common;

/// <summary>Word processors write the box of a task as a character at the start of the item.</summary>
internal static class TaskMark
{
    /// <summary>Removes the box and returns whether it was ticked, or null when there is none.</summary>
    public static bool? Take(List<BlockNode> blocks)
    {
        if (blocks.Count == 0 || blocks[0] is not ParagraphNode { Inlines.Count: > 0 } paragraph ||
            paragraph.Inlines[0] is not TextRunNode { Text: ['☐' or '☑' or '☒', ..] } first)
        {
            return null;
        }

        blocks[0] = new ParagraphNode([new TextRunNode(first.Text[1..].TrimStart()), .. paragraph.Inlines.Skip(1)]);
        return first.Text[0] != '☐';
    }
}