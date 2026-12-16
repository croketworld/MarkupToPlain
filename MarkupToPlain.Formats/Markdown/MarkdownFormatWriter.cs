using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Markdown;

/// <summary>Serializes an intermediate <see cref="Document"/> into CommonMark/GFM Markdown.</summary>
public sealed class MarkdownFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => MarkdownFormatReader.MarkdownDescriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        return LossReport.Empty;
    }

    /// <inheritdoc />
    public async Task<FormatWriteResult> WriteAsync(
        Document document,
        FormatOutput output,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var sb = new StringBuilder();
        WriteBlocks(sb, document.Blocks, indentLevel: 0);

        WriteFootnotesIfEnabled(sb, document, options);

        var markdown = sb.ToString().TrimEnd();
        var bytes = output.Encoding.GetBytes(markdown);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, markdown);
    }

    private static void WriteFootnotesIfEnabled(StringBuilder sb, Document document, ConversionOptions options)
    {
        if (!options.IncludeFootnotes || document.Footnotes.Count == 0)
        {
            return;
        }

        sb.AppendLine();
        for (var i = 0; i < document.Footnotes.Count; i++)
        {
            var fn = document.Footnotes[i];
            var fnBody = new StringBuilder();
            WriteBlocks(fnBody, fn.Blocks, 0);
            sb.Append("[^").Append(fn.Label).Append("]: ").AppendLine(fnBody.ToString().Trim());
        }
    }

    private static void WriteBlocks(StringBuilder sb, IReadOnlyList<BlockNode> blocks, int indentLevel)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            WriteBlock(sb, blocks[i], indentLevel);
            AppendBlockSeparatorIfNeeded(sb, i, blocks.Count);
        }
    }

    private static void AppendBlockSeparatorIfNeeded(StringBuilder sb, int index, int totalCount)
    {
        if (index < totalCount - 1)
        {
            sb.AppendLine();
        }
    }

    private static void WriteBlock(StringBuilder sb, BlockNode block, int indentLevel)
    {
        switch (block)
        {
            case SectionNode section:
                WriteSection(sb, section, indentLevel);
                break;
            case HeadingNode heading:
                sb.Append('#', heading.Level).Append(' ');
                WriteInlines(sb, heading.Inlines);
                sb.AppendLine();
                break;
            case ParagraphNode paragraph:
                WriteInlines(sb, paragraph.Inlines);
                sb.AppendLine();
                break;
            case BlockQuoteNode quote:
                WriteBlockQuote(sb, quote);
                break;
            case CodeBlockNode code:
                sb.Append("```").AppendLine(code.Language ?? string.Empty);
                sb.AppendLine(code.Code.TrimEnd('\r', '\n'));
                sb.AppendLine("```");
                break;
            case ThematicBreakNode:
                sb.AppendLine("---");
                break;
            case ListNode list:
                WriteList(sb, list, indentLevel);
                break;
            case TableNode table:
                WriteMarkdownTable(sb, table);
                break;
        }
    }

    private static void WriteSection(StringBuilder sb, SectionNode section, int indentLevel)
    {
        if (!string.IsNullOrWhiteSpace(section.Title))
        {
            sb.Append("## ").AppendLine(section.Title);
            sb.AppendLine();
        }

        WriteBlocks(sb, section.Children, indentLevel);
    }

    private static void WriteBlockQuote(StringBuilder sb, BlockQuoteNode quote)
    {
        var qBuilder = new StringBuilder();
        WriteBlocks(qBuilder, quote.Children, 0);
        var lines = qBuilder.ToString().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            sb.Append("> ").AppendLine(lines[i]);
        }
    }

    private static void WriteList(StringBuilder sb, ListNode list, int indentLevel)
    {
        for (var i = 0; i < list.Items.Count; i++)
        {
            WriteListItem(sb, list, i, indentLevel);
        }
    }

    private static void WriteListItem(StringBuilder sb, ListNode list, int index, int indentLevel)
    {
        var item = list.Items[index];
        var marker = list.IsOrdered
            ? string.Concat((list.StartNumber + index).ToString(CultureInfo.InvariantCulture), ". ")
            : "- ";
        if (item.IsChecked is bool check)
        {
            marker = string.Concat(marker, check ? "[x] " : "[ ] ");
        }

        var itemBuilder = new StringBuilder();
        WriteBlocks(itemBuilder, item.Children, indentLevel + 1);
        sb.Append(' ', indentLevel * 2).Append(marker).AppendLine(itemBuilder.ToString().Trim());
    }

    private static void WriteMarkdownTable(StringBuilder sb, TableNode table)
    {
        for (var r = 0; r < table.Rows.Count; r++)
        {
            WriteMarkdownTableRow(sb, table.Rows[r]);
            WriteMarkdownTableHeaderSeparatorIfFirst(sb, r, table.Rows[r].Cells.Count);
        }
    }

    private static void WriteMarkdownTableRow(StringBuilder sb, TableRowNode row)
    {
        sb.Append('|');
        for (var c = 0; c < row.Cells.Count; c++)
        {
            var cellSb = new StringBuilder();
            WriteBlocks(cellSb, row.Cells[c].Blocks, 0);
            sb.Append(' ').Append(cellSb.ToString().ReplaceLineEndings(" ").Trim()).Append(" |");
        }

        sb.AppendLine();
    }

    private static void WriteMarkdownTableHeaderSeparatorIfFirst(StringBuilder sb, int rowIndex, int columnCount)
    {
        if (rowIndex != 0)
        {
            return;
        }

        sb.Append('|');
        for (var c = 0; c < columnCount; c++)
        {
            sb.Append(" --- |");
        }

        sb.AppendLine();
    }

    private static void WriteInlines(StringBuilder sb, IReadOnlyList<InlineNode> inlines)
    {
        for (var i = 0; i < inlines.Count; i++)
        {
            WriteInline(sb, inlines[i]);
        }
    }

    private static void WriteInline(StringBuilder sb, InlineNode inline)
    {
        switch (inline)
        {
            case TextRunNode text:
                sb.Append(text.Text);
                break;
            case EmphasisNode em:
                sb.Append('*');
                WriteInlines(sb, em.Inlines);
                sb.Append('*');
                break;
            case StrongNode strong:
                sb.Append("**");
                WriteInlines(sb, strong.Inlines);
                sb.Append("**");
                break;
            case CodeSpanNode code:
                sb.Append('`').Append(code.Code).Append('`');
                break;
            case LinkNode link:
                sb.Append('[');
                WriteInlines(sb, link.Inlines);
                sb.Append("](").Append(link.Target).Append(')');
                break;
            case ImageNode image:
                sb.Append("![").Append(image.AlternativeText ?? string.Empty).Append("](").Append(image.Source).Append(')');
                break;
            case InlineMathNode math:
                sb.Append('$').Append(math.Expression).Append('$');
                break;
            case LineBreakNode lineBreak:
                sb.Append(lineBreak.IsHard ? "  \n" : " ");
                break;
        }
    }
}
