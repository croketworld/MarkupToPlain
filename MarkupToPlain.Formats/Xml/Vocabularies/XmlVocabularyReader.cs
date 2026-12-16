using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Xml.Vocabularies;

/// <summary>Reads specialized XML document vocabularies (DocBook, DITA, JATS, TEI, OPML) on top of safe XML parsing.</summary>
public sealed class XmlVocabularyReader : IFormatReader
{
    private const string OpmlFormatId = "OPML";

    private readonly FormatDescriptor _descriptor;

    /// <summary>Gets the DocBook descriptor.</summary>
    public static FormatDescriptor DocBookDescriptor { get; } = new(
        new FormatIdentifier("docbook"),
        "DocBook",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".docbook", ".dbk"],
        ["application/docbook+xml"],
        "DocBook 5.x subset",
        "Extracts titles, sections, paragraphs, and lists using safe XML parsing.");

    /// <summary>Gets the DITA descriptor.</summary>
    public static FormatDescriptor DitaDescriptor { get; } = new(
        new FormatIdentifier("dita"),
        "DITA",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".dita", ".ditamap"],
        ["application/dita+xml"],
        "DITA 1.3 subset",
        "Extracts topic titles, shortdesc, and body paragraphs safely.");

    /// <summary>Gets the JATS descriptor.</summary>
    public static FormatDescriptor JatsDescriptor { get; } = new(
        new FormatIdentifier("jats"),
        "JATS",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".jats"],
        ["application/jats+xml"],
        "NISO JATS subset",
        "Extracts article title, abstract, and body sections safely.");

    /// <summary>Gets the TEI descriptor.</summary>
    public static FormatDescriptor TeiDescriptor { get; } = new(
        new FormatIdentifier("tei"),
        "TEI XML",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".tei"],
        ["application/tei+xml"],
        "TEI P5 subset",
        "Extracts header metadata and body divisions/paragraphs safely.");

    /// <summary>Gets the OPML descriptor.</summary>
    public static FormatDescriptor OpmlDescriptor { get; } = new(
        new FormatIdentifier("opml"),
        "OPML",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".opml"],
        ["text/x-opml"],
        "OPML 2.0",
        "Extracts document title and hierarchical outline items.");

    /// <summary>Initializes a new <see cref="XmlVocabularyReader"/>.</summary>
    public XmlVocabularyReader(FormatDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        _descriptor = descriptor;
    }

    /// <inheritdoc />
    public FormatDescriptor Descriptor => _descriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var xml = await FormatInputTextReader.ReadTextAsync(input, options, cancellationToken).ConfigureAwait(false);
        var diagnostics = new List<Diagnostic>();
        var xdoc = XmlFormatReader.TryParseXml(xml, options, diagnostics);
        if (xdoc is null || xdoc.Root is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        var blocks = new List<BlockNode>();
        var title = string.Equals(_descriptor.Id.Value, OpmlFormatId, StringComparison.Ordinal)
            ? ReadOpmlDocument(xdoc.Root, blocks)
            : ReadVocabularyDocument(xdoc.Root, blocks);

        var metadata = new DocumentMetadata(title, sourceFormat: _descriptor.Id);
        return new FormatReadResult(new Document(blocks, metadata), diagnostics);
    }

    private static string? ReadOpmlDocument(XElement root, List<BlockNode> blocks)
    {
        var title = root.Element("head")?.Element("title")?.Value;
        var body = root.Element("body");
        if (body is not null)
        {
            blocks.Add(ParseOpmlOutlines(body.Elements("outline")));
        }

        return title;
    }

    private static string? ReadVocabularyDocument(XElement root, List<BlockNode> blocks)
    {
        var title = root.Descendants().FirstOrDefault(static e => e.Name.LocalName is "title" or "article-title")?.Value;
        ExtractVocabularyBlocks(root, blocks);
        return title;
    }

    private static ListNode ParseOpmlOutlines(IEnumerable<XElement> outlines) =>
        new(false, outlines.Select(BuildOpmlListItem).ToArray());

    private static ListItemNode BuildOpmlListItem(XElement outline)
    {
        var label = outline.Attribute("text")?.Value ?? outline.Attribute("title")?.Value ?? string.Empty;
        var itemChildren = new List<BlockNode>();
        AppendOpmlLabelIfPresent(outline, label, itemChildren);
        AppendNestedOutlinesIfPresent(outline, itemChildren);
        return new ListItemNode(itemChildren);
    }

    private static void AppendOpmlLabelIfPresent(XElement outline, string label, List<BlockNode> itemChildren)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            return;
        }

        var url = outline.Attribute("xmlUrl")?.Value ?? outline.Attribute("htmlUrl")?.Value;
        InlineNode inline = string.IsNullOrWhiteSpace(url)
            ? new TextRunNode(label)
            : new LinkNode(url, [new TextRunNode(label)]);
        itemChildren.Add(new ParagraphNode([inline]));
    }

    private static void AppendNestedOutlinesIfPresent(XElement outline, List<BlockNode> itemChildren)
    {
        var nested = outline.Elements("outline").ToList();
        if (nested.Count > 0)
        {
            itemChildren.Add(ParseOpmlOutlines(nested));
        }
    }

    private static void ExtractVocabularyBlocks(XElement element, List<BlockNode> output)
    {
        foreach (var child in element.Elements())
        {
            ProcessVocabularyElement(child, output);
        }
    }

    private static void ProcessVocabularyElement(XElement child, List<BlockNode> output)
    {
        switch (child.Name.LocalName.ToUpperInvariant())
        {
            case "TITLE" or "ARTICLE-TITLE":
                AddHeadingIfPresent(child.Value, output);
                break;
            case "P" or "PARA" or "SHORTDESC":
                AddParagraphIfPresent(child.Value, output);
                break;
            default:
                ExtractVocabularyBlocks(child, output);
                break;
        }
    }

    private static void AddHeadingIfPresent(string value, List<BlockNode> output)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            output.Add(new HeadingNode(1, [new TextRunNode(value.Trim())]));
        }
    }

    private static void AddParagraphIfPresent(string value, List<BlockNode> output)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            output.Add(new ParagraphNode([new TextRunNode(value.Trim())]));
        }
    }
}
