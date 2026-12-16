using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Html;

/// <summary>Serializes an intermediate <see cref="Document"/> into semantic HTML5.</summary>
public sealed class HtmlFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => HtmlFormatReader.HtmlDescriptor;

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

        var html = Render(document, options);
        var bytes = output.Encoding.GetBytes(html);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, html);
    }

    /// <summary>Renders an intermediate document into HTML5 markup.</summary>
    public static string Render(Document document, ConversionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var effective = options ?? new ConversionOptions();
        var sb = new StringBuilder();
        var langAttr = string.IsNullOrWhiteSpace(document.Metadata.Language)
            ? string.Empty
            : string.Concat(" lang=\"", WebUtility.HtmlEncode(document.Metadata.Language), "\"");

        sb.AppendLine("<!DOCTYPE html>");
        sb.Append("<html").Append(langAttr).AppendLine(">");
        sb.AppendLine("<head>");
        sb.AppendLine("  <meta charset=\"utf-8\" />");
        if (!string.IsNullOrWhiteSpace(document.Metadata.Title))
        {
            sb.Append("  <title>").Append(WebUtility.HtmlEncode(document.Metadata.Title)).AppendLine("</title>");
        }
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");

        if (document.Blocks.Count > 0)
        {
            WriteBlocks(sb, document.Blocks, effective);
        }
        else if (document.StructuredData is not null)
        {
            WriteStructuredHtml(sb, document.StructuredData);
        }

        sb.AppendLine("</body>");
        sb.Append("</html>");
        return sb.ToString();
    }

    private static void WriteBlocks(StringBuilder sb, IReadOnlyList<BlockNode> blocks, ConversionOptions options)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            WriteBlock(sb, blocks[i], options);
        }
    }

    private static void WriteBlock(StringBuilder sb, BlockNode block, ConversionOptions options)
    {
        switch (block)
        {
            case SectionNode section:
                sb.AppendLine("<section>");
                WriteBlocks(sb, section.Children, options);
                sb.AppendLine("</section>");
                break;

            case HeadingNode heading:
                var tag = string.Concat("h", heading.Level.ToString(CultureInfo.InvariantCulture));
                sb.Append('<').Append(tag).Append('>');
                WriteInlines(sb, heading.Inlines);
                sb.Append("</").Append(tag).AppendLine(">");
                break;

            case ParagraphNode paragraph:
                sb.Append("<p>");
                WriteInlines(sb, paragraph.Inlines);
                sb.AppendLine("</p>");
                break;

            case BlockQuoteNode quote:
                sb.AppendLine("<blockquote>");
                WriteBlocks(sb, quote.Children, options);
                sb.AppendLine("</blockquote>");
                break;

            case CodeBlockNode code:
                var lang = string.IsNullOrWhiteSpace(code.Language)
                    ? string.Empty
                    : string.Concat(" class=\"language-", WebUtility.HtmlEncode(code.Language), "\"");
                sb.Append("<pre><code").Append(lang).Append('>')
                    .Append(WebUtility.HtmlEncode(code.Code))
                    .AppendLine("</code></pre>");
                break;

            case ThematicBreakNode:
                sb.AppendLine("<hr />");
                break;

            case ListNode list:
                WriteList(sb, list, options);
                break;

            case TableNode table:
                WriteTable(sb, table, options);
                break;

            case UnknownNode unknown:
                sb.Append("<!-- ").Append(WebUtility.HtmlEncode(unknown.ElementName)).Append(" --><pre>")
                    .Append(WebUtility.HtmlEncode(unknown.RawText))
                    .AppendLine("</pre>");
                break;
        }
    }

    private static void WriteList(StringBuilder sb, ListNode list, ConversionOptions options)
    {
        var listTag = list.IsOrdered ? "ol" : "ul";
        sb.Append('<').Append(listTag).AppendLine(">");
        for (var i = 0; i < list.Items.Count; i++)
        {
            sb.Append("<li>");
            WriteBlocks(sb, list.Items[i].Children, options);
            sb.AppendLine("</li>");
        }

        sb.Append("</").Append(listTag).AppendLine(">");
    }

    private static void WriteTable(StringBuilder sb, TableNode table, ConversionOptions options)
    {
        sb.AppendLine("<table>");
        AppendTableCaptionIfPresent(sb, table.Caption);
        for (var r = 0; r < table.Rows.Count; r++)
        {
            WriteTableRow(sb, table.Rows[r], options);
        }

        sb.AppendLine("</table>");
    }

    private static void AppendTableCaptionIfPresent(StringBuilder sb, string? caption)
    {
        if (!string.IsNullOrWhiteSpace(caption))
        {
            sb.Append("<caption>").Append(WebUtility.HtmlEncode(caption)).AppendLine("</caption>");
        }
    }

    private static void WriteTableRow(StringBuilder sb, TableRowNode row, ConversionOptions options)
    {
        sb.Append("<tr>");
        for (var c = 0; c < row.Cells.Count; c++)
        {
            WriteTableCell(sb, row.Cells[c], options);
        }

        sb.AppendLine("</tr>");
    }

    private static void WriteTableCell(StringBuilder sb, TableCellNode cell, ConversionOptions options)
    {
        var cellTag = cell.IsHeader ? "th" : "td";
        sb.Append('<').Append(cellTag).Append('>');
        WriteBlocks(sb, cell.Blocks, options);
        sb.Append("</").Append(cellTag).Append('>');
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
                sb.Append(WebUtility.HtmlEncode(text.Text));
                break;
            case EmphasisNode em:
                sb.Append("<em>");
                WriteInlines(sb, em.Inlines);
                sb.Append("</em>");
                break;
            case StrongNode strong:
                sb.Append("<strong>");
                WriteInlines(sb, strong.Inlines);
                sb.Append("</strong>");
                break;
            case CodeSpanNode code:
                sb.Append("<code>").Append(WebUtility.HtmlEncode(code.Code)).Append("</code>");
                break;
            case LinkNode link:
                sb.Append("<a href=\"").Append(WebUtility.HtmlEncode(link.Target)).Append("\">");
                WriteInlines(sb, link.Inlines);
                sb.Append("</a>");
                break;
            case ImageNode image:
                sb.Append("<img src=\"").Append(WebUtility.HtmlEncode(image.Source)).Append("\" alt=\"")
                    .Append(WebUtility.HtmlEncode(image.AlternativeText ?? string.Empty)).Append("\" />");
                break;
            case InlineMathNode math:
                sb.Append("<span class=\"math\">").Append(WebUtility.HtmlEncode(math.Expression)).Append("</span>");
                break;
            case LineBreakNode lineBreak:
                sb.Append(lineBreak.IsHard ? "<br />" : " ");
                break;
        }
    }

    private static void WriteStructuredHtml(StringBuilder sb, StructuredValue value)
    {
        switch (value.Kind)
        {
            case StructuredValueKind.Mapping:
                WriteStructuredObjectHtml(sb, value);
                break;
            case StructuredValueKind.Array:
                WriteStructuredArrayHtml(sb, value);
                break;
            default:
                sb.Append(WebUtility.HtmlEncode(value.RawScalar ?? string.Empty));
                break;
        }
    }

    private static void WriteStructuredObjectHtml(StringBuilder sb, StructuredValue value)
    {
        sb.AppendLine("<dl>");
        for (var i = 0; i < value.ObjectEntries.Count; i++)
        {
            var entry = value.ObjectEntries[i];
            sb.Append("<dt>").Append(WebUtility.HtmlEncode(entry.Key)).Append("</dt><dd>");
            WriteStructuredHtml(sb, entry.Value);
            sb.AppendLine("</dd>");
        }

        sb.AppendLine("</dl>");
    }

    private static void WriteStructuredArrayHtml(StringBuilder sb, StructuredValue value)
    {
        sb.AppendLine("<ul>");
        for (var i = 0; i < value.ArrayItems.Count; i++)
        {
            sb.Append("<li>");
            WriteStructuredHtml(sb, value.ArrayItems[i]);
            sb.AppendLine("</li>");
        }

        sb.AppendLine("</ul>");
    }
}
