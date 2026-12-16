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

namespace MarkupToPlain.Formats.AsciiDoc;

/// <summary>Serializes an intermediate <see cref="Document"/> into AsciiDoc.</summary>
public sealed class AsciiDocFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => AsciiDocFormatReader.AsciiDocDescriptor;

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
        WriteDocumentHeader(sb, document.Metadata, options);
        WriteBlocks(sb, document.Blocks);
        var rendered = sb.ToString().TrimEnd();
        var bytes = output.Encoding.GetBytes(rendered);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, rendered);
    }

    private static void WriteDocumentHeader(StringBuilder sb, DocumentMetadata metadata, ConversionOptions options)
    {
        if (!options.IncludeMetadata || string.IsNullOrWhiteSpace(metadata.Title))
        {
            return;
        }

        sb.Append("= ").AppendLine(metadata.Title);
        AppendAuthorHeaderIfPresent(sb, metadata.Author);
        sb.AppendLine();
    }

    private static void AppendAuthorHeaderIfPresent(StringBuilder sb, string? author)
    {
        if (!string.IsNullOrWhiteSpace(author))
        {
            sb.Append(":author: ").AppendLine(author);
        }
    }

    private static void WriteBlocks(StringBuilder sb, IReadOnlyList<BlockNode> blocks)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            WriteBlock(sb, blocks[i]);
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

    private static void WriteBlock(StringBuilder sb, BlockNode block)
    {
        switch (block)
        {
            case SectionNode section:
                WriteSection(sb, section);
                break;
            case HeadingNode heading:
                WriteHeading(sb, heading);
                break;
            case ParagraphNode paragraph:
                WriteInlines(sb, paragraph.Inlines);
                sb.AppendLine();
                break;
            case BlockQuoteNode quote:
                WriteBlockQuote(sb, quote);
                break;
            case CodeBlockNode code:
                WriteCodeBlock(sb, code);
                break;
            case ThematicBreakNode:
                sb.AppendLine("'''");
                break;
            case ListNode list:
                WriteList(sb, list);
                break;
            case TableNode table:
                WriteTable(sb, table);
                break;
        }
    }

    private static void WriteSection(StringBuilder sb, SectionNode section)
    {
        if (!string.IsNullOrWhiteSpace(section.Title))
        {
            sb.Append("== ").AppendLine(section.Title);
            sb.AppendLine();
        }

        WriteBlocks(sb, section.Children);
    }

    private static void WriteHeading(StringBuilder sb, HeadingNode heading)
    {
        sb.Append('=', heading.Level).Append(' ');
        WriteInlines(sb, heading.Inlines);
        sb.AppendLine();
    }

    private static void WriteBlockQuote(StringBuilder sb, BlockQuoteNode quote)
    {
        var quoteSb = new StringBuilder();
        WriteBlocks(quoteSb, quote.Children);
        var quoteLines = quoteSb.ToString().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        for (var i = 0; i < quoteLines.Length; i++)
        {
            sb.Append("> ").AppendLine(quoteLines[i]);
        }
    }

    private static void WriteCodeBlock(StringBuilder sb, CodeBlockNode code)
    {
        if (!string.IsNullOrWhiteSpace(code.Language))
        {
            sb.Append("[source,").Append(code.Language).AppendLine("]");
        }

        sb.AppendLine("----");
        sb.AppendLine(code.Code.TrimEnd('\r', '\n'));
        sb.AppendLine("----");
    }

    private static void WriteList(StringBuilder sb, ListNode list)
    {
        var marker = list.IsOrdered ? ". " : "* ";
        for (var i = 0; i < list.Items.Count; i++)
        {
            var itemSb = new StringBuilder();
            WriteBlocks(itemSb, list.Items[i].Children);
            sb.Append(marker).AppendLine(itemSb.ToString().Trim());
        }
    }

    private static void WriteTable(StringBuilder sb, TableNode table)
    {
        sb.AppendLine("|===");
        for (var r = 0; r < table.Rows.Count; r++)
        {
            WriteTableRow(sb, table.Rows[r]);
        }

        sb.AppendLine("|===");
    }

    private static void WriteTableRow(StringBuilder sb, TableRowNode row)
    {
        for (var c = 0; c < row.Cells.Count; c++)
        {
            var cellSb = new StringBuilder();
            WriteBlocks(cellSb, row.Cells[c].Blocks);
            sb.Append('|').Append(cellSb.ToString().ReplaceLineEndings(" ").Trim()).Append(' ');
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
                sb.Append('_');
                WriteInlines(sb, em.Inlines);
                sb.Append('_');
                break;
            case StrongNode strong:
                sb.Append('*');
                WriteInlines(sb, strong.Inlines);
                sb.Append('*');
                break;
            case CodeSpanNode code:
                sb.Append('`').Append(code.Code).Append('`');
                break;
            case LinkNode link:
                sb.Append("link:").Append(link.Target).Append('[');
                WriteInlines(sb, link.Inlines);
                sb.Append(']');
                break;
            case ImageNode image:
                sb.Append("image::").Append(image.Source).Append('[').Append(image.AlternativeText ?? string.Empty).Append(']');
                break;
            case InlineMathNode math:
                sb.Append(math.Expression);
                break;
            case LineBreakNode lineBreak:
                sb.Append(lineBreak.IsHard ? " +\n" : " ");
                break;
        }
    }
}
