using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
using MarkupToPlain.Formats.Common;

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
        return LossReport.Empty; // Everything has an element of its own.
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

        var declaration = new XDeclaration("1.0", output.Encoding.WebName, null);
        var xdoc = document.Source is XDocument source
            ? new XDocument(declaration, source.Nodes())
            : new XDocument(declaration, document.StructuredData is not null
                ? BuildRoot(document.StructuredData, repeatsElements: document.Metadata.SourceFormat == XmlFormatReader.XmlDescriptor.Id)
                : DocumentToElement(document, options));
        var settings = new XmlWriterSettings
        {
            Indent = options.IndentSize > 0,
            IndentChars = new string(' ', options.IndentSize),
            Encoding = output.Encoding,
            NewLineChars = "\n",
            OmitXmlDeclaration = false
        };

        var xml = SerializeXDocument(xdoc, settings, output.Encoding);
        var bytes = output.Encoding.GetBytes(xml);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, xml);
    }

    private static string SerializeXDocument(XDocument xdoc, XmlWriterSettings settings, Encoding encoding)
    {
        using var textWriter = new EncodedStringWriter(encoding);
        using (var xmlWriter = XmlWriter.Create(textWriter, settings))
        {
            xdoc.Save(xmlWriter);
        }

        return textWriter.ToString();
    }

    private static XElement DocumentToElement(Document document, ConversionOptions options)
    {
        var root = new XElement("document");
        AddAttribute(root, "title", document.Metadata.Title);
        AddAttribute(root, "author", document.Metadata.Author);
        AddAttribute(root, "language", document.Metadata.Language);
        root.Add(document.Blocks.Select(BlockToElement));
        root.Add(new DocumentNotes(document, options).All.Select(static note =>
            new XElement(note.IsEndnote ? "endnote" : "footnote", new XAttribute("label", Clean(note.Label)), note.Blocks.Select(BlockToElement))));
        return root;
    }

    private static void AddAttribute(XElement element, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            element.Add(new XAttribute(name, Clean(value)));
        }
    }

    private static XElement BlockToElement(BlockNode block)
    {
        switch (block)
        {
            case SectionNode section:
                var element = new XElement("section", section.Children.Select(BlockToElement));
                AddAttribute(element, "title", section.Title);
                return element;
            case HeadingNode heading:
                return new XElement("heading", new XAttribute("level", heading.Level), heading.Inlines.SelectMany(InlineToNodes));
            case ParagraphNode paragraph:
                return new XElement("paragraph", paragraph.Inlines.SelectMany(InlineToNodes));
            case BlockQuoteNode quote:
                return new XElement("blockquote", quote.Children.Select(BlockToElement));
            case CodeBlockNode code:
                var codeElement = new XElement("codeblock", Clean(code.Code));
                AddAttribute(codeElement, "language", code.Language);
                return codeElement;
            case ThematicBreakNode:
                return new XElement("hr");
            case ListNode list:
                return ListToElement(list);
            case TableNode table:
                return TableToElement(table);
            case UnknownNode unknown:
                return new XElement("raw", new XAttribute("format", Clean(unknown.OriginFormat)), Clean(unknown.RawText));
            default:
                return new XElement("block");
        }
    }

    private static XElement ListToElement(ListNode list) =>
        new("list",
            new XAttribute("ordered", list.IsOrdered),
            list.IsOrdered && list.StartNumber != 1 ? new XAttribute("start", list.StartNumber) : null,
            list.Items.Select(static item => new XElement("item",
                item.IsChecked is { } isChecked ? new XAttribute("checked", isChecked) : null,
                item.Children.Select(BlockToElement))));

    private static XElement TableToElement(TableNode table)
    {
        var element = new XElement("table", table.Rows.Select(static row => new XElement("row", row.Cells.Select(cell =>
            new XElement(cell.IsHeader || row.IsHeader ? "header" : "cell",
                cell.ColumnSpan > 1 ? new XAttribute("colspan", cell.ColumnSpan) : null,
                cell.RowSpan > 1 ? new XAttribute("rowspan", cell.RowSpan) : null,
                cell.Blocks.Select(BlockToElement))))));
        AddAttribute(element, "caption", table.Caption);
        return element;
    }

    private static IEnumerable<XNode> InlineToNodes(InlineNode inline)
    {
        IEnumerable<XNode> Children() => inline.EnumerateChildren().OfType<InlineNode>().SelectMany(InlineToNodes);
        return inline switch
        {
            TextRunNode text => [new XText(Clean(text.Text))],
            StrongNode => [new XElement("strong", Children())],
            EmphasisNode => [new XElement("em", Children())],
            CodeSpanNode code => [new XElement("code", Clean(code.Code))],
            LinkNode link => [new XElement("link", new XAttribute("href", Clean(link.Target)), Children())],
            ImageNode image => [new XElement("image", new XAttribute("src", Clean(image.Source)), new XAttribute("alt", Clean(image.AlternativeText ?? string.Empty)))],
            InlineMathNode math => [new XElement("math", Clean(math.Expression))],
            LineBreakNode { IsHard: true } => [new XElement("br")],
            LineBreakNode => [new XText(" ")],
            _ => Children()
        };
    }

    /// <summary>Data with a single name, as XML files give, uses that name for the main element.</summary>
    private static XElement BuildRoot(StructuredValue data, bool repeatsElements) =>
        data is { Kind: StructuredValueKind.Mapping, ObjectEntries: [{ Value.Kind: not StructuredValueKind.Array } single] } && !single.Key.StartsWith('@', StringComparison.Ordinal) && !single.Key.StartsWith('#', StringComparison.Ordinal)
            ? ValueToElement(single.Key, single.Value, repeatsElements)
            : ValueToElement("document", data, repeatsElements);

    private static XElement ValueToElement(string name, StructuredValue value, bool repeatsElements)
    {
        var validName = SanitizeName(name);
        var element = new XElement(validName);
        if (validName != name)
        {
            element.Add(new XAttribute("name", Clean(name)));
        }

        foreach (var entry in value.ObjectEntries)
        {
            AddEntry(element, entry, repeatsElements);
        }

        element.Add(value.ArrayItems.Select(item => ValueToElement("item", item, repeatsElements)));
        if (value.Kind is not (StructuredValueKind.Mapping or StructuredValueKind.Array) && !string.IsNullOrEmpty(value.RawScalar))
        {
            element.Add(Clean(value.RawScalar));
        }

        return element;
    }

    private static void AddEntry(XElement element, KeyValuePair<string, StructuredValue> entry, bool repeatsElements)
    {
        if (entry.Key.StartsWith('@', StringComparison.Ordinal) && entry.Key.Length > 1 && entry.Value.Kind is not (StructuredValueKind.Mapping or StructuredValueKind.Array))
        {
            element.SetAttributeValue(SanitizeName(entry.Key[1..]), Clean(entry.Value.RawScalar ?? string.Empty));
        }
        else if (entry.Key == "#text")
        {
            element.Add(Clean(entry.Value.RawScalar ?? string.Empty));
        }
        else if (repeatsElements && entry.Value.Kind == StructuredValueKind.Array)
        {
            element.Add(entry.Value.ArrayItems.Select(item => ValueToElement(entry.Key, item, repeatsElements)));
        }
        else
        {
            element.Add(ValueToElement(entry.Key, entry.Value, repeatsElements));
        }
    }

    /// <summary>Removes the control characters that XML does not allow.</summary>
    private static string Clean(string text)
    {
        var output = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (i + 1 < text.Length && char.IsSurrogatePair(text[i], text[i + 1]))
            {
                output.Append(text[i]).Append(text[++i]);
            }
            else if (XmlConvert.IsXmlChar(text[i]))
            {
                output.Append(text[i]);
            }
        }

        return output.ToString();
    }

    private static string SanitizeName(string candidate)
    {
        var name = string.Concat(candidate.Select(static c => c != ':' && XmlConvert.IsNCNameChar(c) ? c : '_'));
        return name.Length > 0 && XmlConvert.IsStartNCNameChar(name[0]) ? name : "_" + name;
    }

    /// <summary>The declaration of the file takes the encoding from the writer, which would always be UTF-16.</summary>
    private sealed class EncodedStringWriter(Encoding encoding) : StringWriter(CultureInfo.InvariantCulture)
    {
        public override Encoding Encoding { get; } = encoding;
    }}
