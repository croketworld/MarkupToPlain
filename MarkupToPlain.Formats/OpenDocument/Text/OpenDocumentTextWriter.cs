using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.OpenDocument.Text;

/// <summary>Serializes an intermediate <see cref="Document"/> into an OpenDocument Text (.odt) package.</summary>
public sealed class OpenDocumentTextWriter : IFormatWriter
{
    private const string OdtMimeType = "application/vnd.oasis.opendocument.text";

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OpenDocumentTextReader.OdtDescriptor;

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

        var officeText = new XElement(OpenDocumentMetadataHelper.OfficeNs + "text");
        WriteBlocks(officeText, document.Blocks);

        var contentDoc = new XDocument(
            new XElement(OpenDocumentMetadataHelper.OfficeNs + "document-content",
                new XAttribute(XNamespace.Xmlns + "office", OpenDocumentMetadataHelper.OfficeNs.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "text", OpenDocumentMetadataHelper.TextNs.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "table", OpenDocumentMetadataHelper.TableNs.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "xlink", OpenDocumentMetadataHelper.XlinkNs.NamespaceName),
                new XAttribute(OpenDocumentMetadataHelper.OfficeNs + "version", "1.4"),
                new XElement(OpenDocumentMetadataHelper.OfficeNs + "body", officeText)));

        await OpenDocumentMetadataHelper
            .WriteOdfPackageAsync(output.Stream, OdtMimeType, contentDoc, document.Metadata, cancellationToken)
            .ConfigureAwait(false);

        return new FormatWriteResult(true);
    }

    private static void WriteBlocks(XElement parent, IReadOnlyList<BlockNode> blocks)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            WriteBlock(parent, blocks[i]);
        }
    }

    private static void WriteBlock(XElement parent, BlockNode block)
    {
        switch (block)
        {
            case SectionNode section:
                WriteBlocks(parent, section.Children);
                break;
            case HeadingNode heading:
                parent.Add(BuildHeadingElement(heading));
                break;
            case ParagraphNode paragraph:
                parent.Add(BuildParagraphElement(paragraph));
                break;
            case CodeBlockNode code:
                parent.Add(new XElement(OpenDocumentMetadataHelper.TextNs + "p", code.Code));
                break;
            case BlockQuoteNode quote:
                WriteBlocks(parent, quote.Children);
                break;
            case ListNode list:
                parent.Add(BuildListElement(list));
                break;
            case TableNode table:
                parent.Add(BuildTableElement(table));
                break;
        }
    }

    private static XElement BuildHeadingElement(HeadingNode heading)
    {
        var h = new XElement(
            OpenDocumentMetadataHelper.TextNs + "h",
            new XAttribute(OpenDocumentMetadataHelper.TextNs + "outline-level", heading.Level.ToString(CultureInfo.InvariantCulture)));
        AppendInlines(h, heading.Inlines);
        return h;
    }

    private static XElement BuildParagraphElement(ParagraphNode paragraph)
    {
        var p = new XElement(OpenDocumentMetadataHelper.TextNs + "p");
        AppendInlines(p, paragraph.Inlines);
        return p;
    }

    private static XElement BuildListElement(ListNode list)
    {
        var ul = new XElement(OpenDocumentMetadataHelper.TextNs + "list");
        for (var idx = 0; idx < list.Items.Count; idx++)
        {
            var li = new XElement(OpenDocumentMetadataHelper.TextNs + "list-item");
            WriteBlocks(li, list.Items[idx].Children);
            ul.Add(li);
        }

        return ul;
    }

    private static XElement BuildTableElement(TableNode table)
    {
        var tbl = new XElement(OpenDocumentMetadataHelper.TableNs + "table");
        if (!string.IsNullOrWhiteSpace(table.Caption))
        {
            tbl.Add(new XAttribute(OpenDocumentMetadataHelper.TableNs + "name", table.Caption));
        }

        for (var r = 0; r < table.Rows.Count; r++)
        {
            tbl.Add(BuildTableRowElement(table.Rows[r]));
        }

        return tbl;
    }

    private static XElement BuildTableRowElement(TableRowNode row)
    {
        var tr = new XElement(OpenDocumentMetadataHelper.TableNs + "table-row");
        for (var c = 0; c < row.Cells.Count; c++)
        {
            var tc = new XElement(OpenDocumentMetadataHelper.TableNs + "table-cell");
            WriteBlocks(tc, row.Cells[c].Blocks);
            tr.Add(tc);
        }

        return tr;
    }

    private static void AppendInlines(XElement parent, IReadOnlyList<InlineNode> inlines)
    {
        for (var i = 0; i < inlines.Count; i++)
        {
            AppendInline(parent, inlines[i]);
        }
    }

    private static void AppendInline(XElement parent, InlineNode inline)
    {
        switch (inline)
        {
            case TextRunNode text:
                parent.Add(new XText(text.Text));
                break;
            case EmphasisNode em:
                AppendInlines(parent, em.Inlines);
                break;
            case StrongNode strong:
                AppendInlines(parent, strong.Inlines);
                break;
            case CodeSpanNode code:
                parent.Add(new XText(code.Code));
                break;
            case LinkNode link:
                parent.Add(BuildLinkElement(link));
                break;
            case ImageNode img when !string.IsNullOrWhiteSpace(img.AlternativeText):
                parent.Add(new XText(img.AlternativeText));
                break;
            case LineBreakNode br when br.IsHard:
                parent.Add(new XElement(OpenDocumentMetadataHelper.TextNs + "line-break"));
                break;
            case LineBreakNode:
                parent.Add(new XText(" "));
                break;
        }
    }

    private static XElement BuildLinkElement(LinkNode link)
    {
        var a = new XElement(
            OpenDocumentMetadataHelper.TextNs + "a",
            new XAttribute(OpenDocumentMetadataHelper.XlinkNs + "type", "simple"),
            new XAttribute(OpenDocumentMetadataHelper.XlinkNs + "href", link.Target));
        AppendInlines(a, link.Inlines);
        return a;
    }
}
