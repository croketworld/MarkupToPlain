using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;

namespace MarkupToPlain.Core.Text;

public sealed partial class PlainTextWriter
{
    private static void AppendMetadata(StringBuilder builder, DocumentMetadata metadata, PlainTextWriterOptions options)
    {
        if (!string.IsNullOrWhiteSpace(metadata.Title))
        {
            builder.AppendLine(options.Profile == PlainTextProfile.Accessible
                ? string.Concat("Title: ", metadata.Title)
                : metadata.Title);
        }

        if (!string.IsNullOrWhiteSpace(metadata.Author))
        {
            builder.AppendLine(string.Concat("Author: ", metadata.Author));
        }

        if (!string.IsNullOrWhiteSpace(metadata.Description))
        {
            builder.AppendLine(metadata.Description);
        }

        if (builder.Length > 0)
        {
            builder.AppendLine();
        }
    }

    private static void AppendFootnotes(
        StringBuilder builder,
        string heading,
        IReadOnlyList<FootnoteNode> notes,
        PlainTextWriterOptions options)
    {
        if (notes.Count == 0)
        {
            return;
        }

        AppendNoteHeading(builder, heading, options);
        for (var i = 0; i < notes.Count; i++)
        {
            AppendSingleNote(builder, notes[i].Label, notes[i].Blocks, options);
        }
    }

    private static void AppendEndnotes(
        StringBuilder builder,
        string heading,
        IReadOnlyList<EndnoteNode> notes,
        PlainTextWriterOptions options)
    {
        if (notes.Count == 0)
        {
            return;
        }

        AppendNoteHeading(builder, heading, options);
        for (var i = 0; i < notes.Count; i++)
        {
            AppendSingleNote(builder, notes[i].Label, notes[i].Blocks, options);
        }
    }

    private static void AppendNoteHeading(StringBuilder builder, string heading, PlainTextWriterOptions options)
    {
        builder.AppendLine();
        if (options.Profile == PlainTextProfile.Accessible)
        {
            builder.AppendLine(string.Concat("[", heading, "]"));
        }
    }

    private static void AppendSingleNote(
        StringBuilder builder,
        string label,
        IReadOnlyList<BlockNode> blocks,
        PlainTextWriterOptions options)
    {
        var noteBuilder = new StringBuilder();
        RenderBlocks(noteBuilder, blocks, options, 0);
        var noteText = noteBuilder.ToString().Trim();
        builder.Append('[').Append(label).Append("] ").AppendLine(noteText);
    }

    private static void RenderBlocks(
        StringBuilder builder,
        IReadOnlyList<BlockNode> blocks,
        PlainTextWriterOptions options,
        int indentLevel,
        bool isListItem = false)
    {
        var hasContent = false;
        for (var i = 0; i < blocks.Count; i++)
        {
            var blockBuilder = new StringBuilder();
            RenderBlock(blockBuilder, blocks[i], options, indentLevel);
            var text = blockBuilder.ToString();
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            // A nested list goes right under the text of its item.
            var isTight = options.Profile == PlainTextProfile.Compact || (isListItem && blocks[i] is ListNode);
            if (hasContent && !isTight)
            {
                builder.AppendLine();
            }

            builder.Append(text);
            hasContent = true;
        }
    }
    private static void RenderBlock(
        StringBuilder builder,
        BlockNode block,
        PlainTextWriterOptions options,
        int indentLevel)
    {
        if (block is SectionNode section)
        {
            RenderSection(builder, section, options, indentLevel);
            return;
        }

        if (block is HeadingNode heading)
        {
            RenderHeading(builder, heading, options, indentLevel);
            return;
        }

        if (block is ParagraphNode paragraph)
        {
            RenderParagraph(builder, paragraph, options, indentLevel);
            return;
        }

        if (block is BlockQuoteNode quote)
        {
            RenderBlockQuote(builder, quote, options, indentLevel);
            return;
        }

        if (block is CodeBlockNode code)
        {
            RenderCodeBlock(builder, code, options, indentLevel);
            return;
        }

        if (block is ThematicBreakNode)
        {
            RenderThematicBreak(builder, options, indentLevel);
            return;
        }

        if (block is ListNode list)
        {
            RenderList(builder, list, options, indentLevel);
            return;
        }

        if (block is TableNode table)
        {
            RenderTable(builder, table, options, indentLevel);
            return;
        }

        if (block is UnknownNode unknown)
        {
            RenderUnknownBlock(builder, unknown, indentLevel);
        }
    }

    private static void RenderSection(
        StringBuilder builder,
        SectionNode section,
        PlainTextWriterOptions options,
        int indentLevel)
    {
        if (!string.IsNullOrWhiteSpace(section.Title))
        {
            AppendIndent(builder, indentLevel);
            builder.AppendLine(section.Title);
        }

        RenderBlocks(builder, section.Children, options, indentLevel);
    }

    private static void RenderHeading(
        StringBuilder builder,
        HeadingNode heading,
        PlainTextWriterOptions options,
        int indentLevel)
    {
        AppendIndent(builder, indentLevel);
        if (options.Profile == PlainTextProfile.Accessible)
        {
            builder.Append("[H").Append(heading.Level.ToString(CultureInfo.InvariantCulture)).Append("] ");
        }

        AppendInlineText(builder, heading.Inlines, options);
        builder.AppendLine();
    }

    private static void RenderParagraph(
        StringBuilder builder,
        ParagraphNode paragraph,
        PlainTextWriterOptions options,
        int indentLevel)
    {
        AppendIndent(builder, indentLevel);
        AppendInlineText(builder, paragraph.Inlines, options);
        builder.AppendLine();
    }

    private static void RenderBlockQuote(
        StringBuilder builder,
        BlockQuoteNode quote,
        PlainTextWriterOptions options,
        int indentLevel)
    {
        var quoteBuilder = new StringBuilder();
        RenderBlocks(quoteBuilder, quote.Children, options, 0);
        var quoteLines = quoteBuilder.ToString().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        for (var i = 0; i < quoteLines.Length; i++)
        {
            AppendBlockQuoteLine(builder, quoteLines[i], options, indentLevel);
        }
    }

    private static void AppendBlockQuoteLine(
        StringBuilder builder,
        string line,
        PlainTextWriterOptions options,
        int indentLevel)
    {
        AppendIndent(builder, indentLevel);
        if (options.Profile == PlainTextProfile.Accessible)
        {
            builder.Append("> ");
        }

        builder.AppendLine(line);
    }

    private static void RenderCodeBlock(
        StringBuilder builder,
        CodeBlockNode code,
        PlainTextWriterOptions options,
        int indentLevel)
    {
        if (options.Profile == PlainTextProfile.Accessible && !string.IsNullOrWhiteSpace(code.Language))
        {
            AppendIndent(builder, indentLevel);
            builder.Append("[Code: ").Append(code.Language).AppendLine("]");
        }

        foreach (var line in code.Code.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'))
        {
            AppendIndent(builder, indentLevel);
            builder.AppendLine(line);
        }
    }

    private static void RenderThematicBreak(StringBuilder builder, PlainTextWriterOptions options, int indentLevel)
    {
        if (options.Profile != PlainTextProfile.Accessible)
        {
            return;
        }

        AppendIndent(builder, indentLevel);
        builder.AppendLine("---");
    }

    private static void RenderUnknownBlock(StringBuilder builder, UnknownNode unknown, int indentLevel)
    {
        if (string.IsNullOrWhiteSpace(unknown.RawText))
        {
            return;
        }

        AppendIndent(builder, indentLevel);
        builder.AppendLine(unknown.RawText);
    }

    private static void RenderList(
        StringBuilder builder,
        ListNode list,
        PlainTextWriterOptions options,
        int indentLevel)
    {
        for (var i = 0; i < list.Items.Count; i++)
        {
            RenderListItem(builder, list, i, options, indentLevel);
        }
    }

    private static void RenderListItem(
        StringBuilder builder,
        ListNode list,
        int index,
        PlainTextWriterOptions options,
        int indentLevel)
    {
        var item = list.Items[index];
        var itemBuilder = new StringBuilder();
        RenderBlocks(itemBuilder, item.Children, options, 0, isListItem: true);
        var itemLines = itemBuilder.ToString().ReplaceLineEndings("\n").Trim('\n').Split('\n');

        AppendIndent(builder, indentLevel);
        var hasMarkers = options.Profile is PlainTextProfile.Readable or PlainTextProfile.Accessible;
        if (hasMarkers)
        {
            builder.Append(BuildListItemPrefix(list, index, item.IsChecked));
        }

        AppendListItemLines(builder, itemLines, hasMarkers ? indentLevel + 1 : indentLevel);
    }
    private static string BuildListItemPrefix(ListNode list, int index, bool? isChecked)
    {
        var prefix = list.IsOrdered
            ? string.Concat((list.StartNumber + index).ToString(CultureInfo.InvariantCulture), ". ")
            : "- ";

        return isChecked is bool checkedState
            ? string.Concat(prefix, checkedState ? "[x] " : "[ ] ")
            : prefix;
    }

    private static void AppendListItemLines(StringBuilder builder, string[] itemLines, int indentLevel)
    {
        builder.AppendLine(itemLines[0]);
        for (var lineIndex = 1; lineIndex < itemLines.Length; lineIndex++)
        {
            if (itemLines[lineIndex].Length > 0)
            {
                AppendIndent(builder, indentLevel);
            }

            builder.AppendLine(itemLines[lineIndex]);
        }
    }
}
