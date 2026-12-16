using System;
using System.Collections.Generic;
using System.Text;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Core.Text;

public sealed partial class PlainTextWriter
{
    private static void RenderStructuredValue(StringBuilder builder, StructuredValue value)
    {
        if (value.Kind == StructuredValueKind.Mapping)
        {
            RenderStructuredObject(builder, value.ObjectEntries);
            return;
        }

        if (value.Kind == StructuredValueKind.Array)
        {
            RenderStructuredArray(builder, value.ArrayItems);
            return;
        }

        if (value.Kind is StructuredValueKind.Text or StructuredValueKind.Number or StructuredValueKind.Boolean &&
            !string.IsNullOrEmpty(value.RawScalar))
        {
            builder.AppendLine(value.RawScalar);
        }
    }

    private static void RenderStructuredObject(StringBuilder builder, IReadOnlyList<KeyValuePair<string, StructuredValue>> entries)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            builder.AppendLine(entries[i].Key);
            RenderStructuredValue(builder, entries[i].Value);
        }
    }

    private static void RenderStructuredArray(StringBuilder builder, IReadOnlyList<StructuredValue> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            RenderStructuredValue(builder, items[i]);
        }
    }

    private static void AppendIndent(StringBuilder builder, int indentLevel)
    {
        for (var i = 0; i < indentLevel; i++)
        {
            builder.Append("  ");
        }
    }

    private static string NormalizeOutput(string raw, PlainTextProfile profile)
    {
        if (profile == PlainTextProfile.Verbatim)
        {
            return raw.ReplaceLineEndings(Environment.NewLine).Trim();
        }

        var lines = raw.ReplaceLineEndings("\n").Split('\n');
        var sb = new StringBuilder();
        for (var i = 0; i < lines.Length; i++)
        {
            AppendNormalizedLine(sb, lines[i], profile, i < lines.Length - 1);
        }

        var joined = sb.ToString();
        if (profile != PlainTextProfile.Compact)
        {
            joined = MultipleBlankLinesRegex().Replace(joined, "\n\n");
        }

        return joined.Replace("\n", Environment.NewLine, StringComparison.Ordinal).Trim();
    }

    private static void AppendNormalizedLine(StringBuilder sb, string line, PlainTextProfile profile, bool hasNextLine)
    {
        var collapsed = InlineWhitespaceRegex().Replace(line, " ").Trim();
        if (profile == PlainTextProfile.Compact && collapsed.Length == 0)
        {
            return;
        }

        sb.Append(collapsed);
        if (hasNextLine)
        {
            sb.Append('\n');
        }
    }

    private static void CountVisualFeatures(
        IReadOnlyList<BlockNode> blocks,
        ref int emphasisCount,
        ref int tableCount,
        ref int imageCount)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            CountSingleBlockFeatures(blocks[i], ref emphasisCount, ref tableCount, ref imageCount);
        }
    }

    private static void CountSingleBlockFeatures(
        BlockNode block,
        ref int emphasisCount,
        ref int tableCount,
        ref int imageCount)
    {
        if (block is SectionNode section)
        {
            CountVisualFeatures(section.Children, ref emphasisCount, ref tableCount, ref imageCount);
            return;
        }

        if (block is BlockQuoteNode quote)
        {
            CountVisualFeatures(quote.Children, ref emphasisCount, ref tableCount, ref imageCount);
            return;
        }

        if (block is ListNode list)
        {
            CountListFeatures(list, ref emphasisCount, ref tableCount, ref imageCount);
            return;
        }

        if (block is TableNode table)
        {
            CountTableFeatures(table, ref emphasisCount, ref tableCount, ref imageCount);
            return;
        }

        if (block is HeadingNode heading)
        {
            CountInlineFeatures(heading.Inlines, ref emphasisCount, ref imageCount);
            return;
        }

        if (block is ParagraphNode paragraph)
        {
            CountInlineFeatures(paragraph.Inlines, ref emphasisCount, ref imageCount);
        }
    }

    private static void CountListFeatures(
        ListNode list,
        ref int emphasisCount,
        ref int tableCount,
        ref int imageCount)
    {
        for (var i = 0; i < list.Items.Count; i++)
        {
            CountVisualFeatures(list.Items[i].Children, ref emphasisCount, ref tableCount, ref imageCount);
        }
    }

    private static void CountTableFeatures(
        TableNode table,
        ref int emphasisCount,
        ref int tableCount,
        ref int imageCount)
    {
        tableCount++;
        for (var r = 0; r < table.Rows.Count; r++)
        {
            CountRowFeatures(table.Rows[r], ref emphasisCount, ref tableCount, ref imageCount);
        }
    }

    private static void CountRowFeatures(
        TableRowNode row,
        ref int emphasisCount,
        ref int tableCount,
        ref int imageCount)
    {
        for (var c = 0; c < row.Cells.Count; c++)
        {
            CountVisualFeatures(row.Cells[c].Blocks, ref emphasisCount, ref tableCount, ref imageCount);
        }
    }

    private static void CountInlineFeatures(
        IReadOnlyList<InlineNode> inlines,
        ref int emphasisCount,
        ref int imageCount)
    {
        for (var i = 0; i < inlines.Count; i++)
        {
            CountSingleInlineFeature(inlines[i], ref emphasisCount, ref imageCount);
        }
    }

    private static void CountSingleInlineFeature(
        InlineNode inline,
        ref int emphasisCount,
        ref int imageCount)
    {
        if (inline is EmphasisNode em)
        {
            emphasisCount++;
            CountInlineFeatures(em.Inlines, ref emphasisCount, ref imageCount);
            return;
        }

        if (inline is StrongNode strong)
        {
            emphasisCount++;
            CountInlineFeatures(strong.Inlines, ref emphasisCount, ref imageCount);
            return;
        }

        if (inline is LinkNode link)
        {
            CountInlineFeatures(link.Inlines, ref emphasisCount, ref imageCount);
            return;
        }

        if (inline is ImageNode)
        {
            imageCount++;
        }
    }
}
