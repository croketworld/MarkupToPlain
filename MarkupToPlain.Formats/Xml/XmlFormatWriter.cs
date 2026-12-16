using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Xml;

/// <summary>Serializes an intermediate <see cref="Document"/> into well-formed XML.</summary>
public sealed class XmlFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => XmlFormatReader.XmlDescriptor;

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

        var root = document.StructuredData is not null
            ? StructuredToElement("document", document.StructuredData)
            : DocumentToElement(document);

        var xdoc = new XDocument(new XDeclaration("1.0", output.Encoding.WebName, null), root);
        var settings = new XmlWriterSettings
        {
            Indent = options.IndentSize > 0,
            IndentChars = new string(' ', options.IndentSize),
            Encoding = output.Encoding,
            OmitXmlDeclaration = false
        };

        var xml = SerializeXDocument(xdoc, settings);
        var bytes = output.Encoding.GetBytes(xml);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, xml);
    }

    private static string SerializeXDocument(XDocument xdoc, XmlWriterSettings settings)
    {
        using var textWriter = new StringWriter();
        using var xmlWriter = XmlWriter.Create(textWriter, settings);
        xdoc.Save(xmlWriter);
        xmlWriter.Flush();
        return textWriter.ToString();
    }

    private static XElement DocumentToElement(Document document)
    {
        var root = new XElement("document");
        if (!string.IsNullOrWhiteSpace(document.Metadata.Title))
        {
            root.Add(new XAttribute("title", document.Metadata.Title));
        }

        for (var i = 0; i < document.Blocks.Count; i++)
        {
            root.Add(BlockToElement(document.Blocks[i]));
        }

        return root;
    }

    private static XElement BlockToElement(BlockNode block) =>
        block switch
        {
            SectionNode section => new XElement(
                SanitizeName(section.Title ?? "section"),
                section.Attributes.Count > 0 ? AttributesToX(section.Attributes) : Array.Empty<object>(),
                ChildrenToElements(section.Children)),
            HeadingNode heading => new XElement("heading", new XAttribute("level", heading.Level), InlinesToText(heading.Inlines)),
            ParagraphNode paragraph => new XElement("paragraph", InlinesToText(paragraph.Inlines)),
            BlockQuoteNode quote => new XElement("blockquote", ChildrenToElements(quote.Children)),
            CodeBlockNode code => new XElement("codeblock", code.Language is null ? Array.Empty<object>() : [new XAttribute("language", code.Language)], code.Code),
            ThematicBreakNode => new XElement("hr"),
            ListNode list => new XElement("list", new XAttribute("ordered", list.IsOrdered), ItemsToElements(list.Items)),
            TableNode table => new XElement("table", RowsToElements(table.Rows)),
            UnknownNode unknown => new XElement(SanitizeName(unknown.ElementName), unknown.RawText),
            _ => new XElement("block")
        };

    private static XAttribute[] AttributesToX(IReadOnlyList<DocumentProperty> attributes)
    {
        var result = new XAttribute[attributes.Count];
        for (var i = 0; i < attributes.Count; i++)
        {
            result[i] = new XAttribute(SanitizeName(attributes[i].Name), attributes[i].Value);
        }

        return result;
    }

    private static XElement[] ChildrenToElements(IReadOnlyList<BlockNode> blocks)
    {
        var result = new XElement[blocks.Count];
        for (var i = 0; i < blocks.Count; i++)
        {
            result[i] = BlockToElement(blocks[i]);
        }

        return result;
    }

    private static XElement[] ItemsToElements(IReadOnlyList<ListItemNode> items)
    {
        var result = new XElement[items.Count];
        for (var i = 0; i < items.Count; i++)
        {
            result[i] = new XElement("item", ChildrenToElements(items[i].Children));
        }

        return result;
    }

    private static XElement[] RowsToElements(IReadOnlyList<TableRowNode> rows)
    {
        var result = new XElement[rows.Count];
        for (var r = 0; r < rows.Count; r++)
        {
            result[r] = BuildRowElement(rows[r]);
        }

        return result;
    }

    private static XElement BuildRowElement(TableRowNode row)
    {
        var rowEl = new XElement("row");
        for (var c = 0; c < row.Cells.Count; c++)
        {
            rowEl.Add(new XElement(row.Cells[c].IsHeader ? "header" : "cell", ChildrenToElements(row.Cells[c].Blocks)));
        }

        return rowEl;
    }

    private static XElement StructuredToElement(string name, StructuredValue value)
    {
        var el = new XElement(SanitizeName(name));
        switch (value.Kind)
        {
            case StructuredValueKind.Mapping:
                PopulateObjectElement(el, value);
                break;
            case StructuredValueKind.Array:
                PopulateArrayElement(el, value);
                break;
            default:
                el.Value = value.RawScalar ?? string.Empty;
                break;
        }

        return el;
    }

    private static void PopulateObjectElement(XElement el, StructuredValue value)
    {
        for (var i = 0; i < value.ObjectEntries.Count; i++)
        {
            AppendObjectEntry(el, value.ObjectEntries[i]);
        }
    }

    private static void AppendObjectEntry(XElement el, KeyValuePair<string, StructuredValue> entry)
    {
        if (entry.Key.StartsWith('@', StringComparison.Ordinal) && entry.Key.Length > 1)
        {
            el.Add(new XAttribute(SanitizeName(entry.Key[1..]), entry.Value.RawScalar ?? string.Empty));
            return;
        }

        if (string.Equals(entry.Key, "#text", StringComparison.Ordinal))
        {
            el.Add(entry.Value.RawScalar ?? string.Empty);
            return;
        }

        el.Add(StructuredToElement(entry.Key, entry.Value));
    }

    private static void PopulateArrayElement(XElement el, StructuredValue value)
    {
        for (var i = 0; i < value.ArrayItems.Count; i++)
        {
            el.Add(StructuredToElement("item", value.ArrayItems[i]));
        }
    }

    private static string InlinesToText(IReadOnlyList<InlineNode> inlines)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < inlines.Count; i++)
        {
            AppendInlineText(sb, inlines[i]);
        }

        return sb.ToString();
    }

    private static void AppendInlineText(StringBuilder sb, InlineNode inline)
    {
        switch (inline)
        {
            case TextRunNode text:
                sb.Append(text.Text);
                break;
            case EmphasisNode em:
                sb.Append(InlinesToText(em.Inlines));
                break;
            case StrongNode strong:
                sb.Append(InlinesToText(strong.Inlines));
                break;
            case CodeSpanNode code:
                sb.Append(code.Code);
                break;
            case LinkNode link:
                sb.Append(InlinesToText(link.Inlines));
                break;
            case ImageNode image:
                sb.Append(image.AlternativeText ?? string.Empty);
                break;
            case InlineMathNode math:
                sb.Append(math.Expression);
                break;
            case LineBreakNode:
                sb.Append('\n');
                break;
        }
    }

    private static string SanitizeName(string candidate)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < candidate.Length; i++)
        {
            AppendSanitizedChar(sb, candidate[i]);
        }

        if (sb.Length == 0 || (!char.IsLetter(sb[0]) && sb[0] != '_'))
        {
            sb.Insert(0, 'n');
        }

        return sb.ToString();
    }

    private static void AppendSanitizedChar(StringBuilder sb, char ch)
    {
        if (char.IsLetterOrDigit(ch) || ch is '_' or '-')
        {
            sb.Append(ch);
        }
    }
}
