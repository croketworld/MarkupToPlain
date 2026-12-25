using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Xml.Vocabularies;

/// <summary>Reads specialized XML document vocabularies (DocBook, DITA, JATS, TEI, OPML) on top of safe XML parsing.</summary>
public sealed partial class XmlVocabularyReader : IFormatReader
{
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
        "Reads sections, lists, tables, code, links, images, and notes. The DTD and external entities are never loaded.");

    /// <summary>Gets the DITA descriptor.</summary>
    public static FormatDescriptor DitaDescriptor { get; } = new(
        new FormatIdentifier("dita"),
        "DITA",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".dita", ".ditamap"],
        ["application/dita+xml"],
        "DITA 1.3 subset",
        "Reads topics, steps, lists, tables, code, links, and notes. The DTD and external entities are never loaded.");

    /// <summary>Gets the JATS descriptor.</summary>
    public static FormatDescriptor JatsDescriptor { get; } = new(
        new FormatIdentifier("jats"),
        "JATS",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".jats"],
        ["application/jats+xml"],
        "NISO JATS subset",
        "Reads title, authors, abstract, sections, lists, tables, and notes. The DTD and external entities are never loaded.");

    /// <summary>Gets the TEI descriptor.</summary>
    public static FormatDescriptor TeiDescriptor { get; } = new(
        new FormatIdentifier("tei"),
        "TEI XML",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".tei"],
        ["application/tei+xml"],
        "TEI P5 subset",
        "Reads header, divisions, lists, tables, verse, and notes. The DTD and external entities are never loaded.");

    /// <summary>Gets the OPML descriptor.</summary>
    public static FormatDescriptor OpmlDescriptor { get; } = new(
        new FormatIdentifier("opml"),
        "OPML",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".opml"],
        ["text/x-opml"],
        "OPML 2.0",
        "Reads the title, the outline hierarchy, its links, and its notes.");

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
        var xdoc = XmlFormatReader.TryParseXml(DecodeNamedEntities(xml), options, diagnostics, ignoreDtd: true);
        if (xdoc is null || xdoc.Root is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        if (xdoc.Root.Name.LocalName == "opml")
        {
            var outline = new List<BlockNode>();
            var title = ReadOpmlDocument(xdoc.Root, outline);
            var author = xdoc.Root.Element("head")?.Element("ownerName")?.Value;
            return new FormatReadResult(new Document(outline, new DocumentMetadata(title, author, sourceFormat: _descriptor.Id)), diagnostics);
        }

        var context = new LineMarkupContext(options);
        var blocks = new XmlVocabularyParser(context, xdoc.Root).Parse();
        var metadata = new DocumentMetadata(context.Title, context.Author, context.Language, sourceFormat: _descriptor.Id);
        return new FormatReadResult(new Document(blocks, metadata, context.BuildFootnotes()), diagnostics);
    }

    /// <summary>The DTD that names characters such as &amp;nbsp; is never loaded, so the usual names are replaced here.</summary>
    private static string DecodeNamedEntities(string xml) =>
        EntityPattern().Replace(xml, static match => match.Groups["name"].Value is "amp" or "lt" or "gt" or "quot" or "apos" ? match.Value : WebUtility.HtmlDecode(match.Value));

    [GeneratedRegex("&(?<name>[A-Za-z][A-Za-z0-9]*);")]
    private static partial Regex EntityPattern();

    private static string? ReadOpmlDocument(XElement root, List<BlockNode> blocks)
    {
        var title = root.Element("head")?.Element("title")?.Value.Trim();
        if (!string.IsNullOrEmpty(title))
        {
            blocks.Add(new HeadingNode(1, [new TextRunNode(title)]));
        }

        var body = root.Element("body");
        if (body is not null && body.HasElements)
        {
            blocks.Add(ParseOpmlOutlines(body.Elements("outline")));
        }

        return title;
    }
    private static ListNode ParseOpmlOutlines(IEnumerable<XElement> outlines) =>
        new(false, outlines.Select(BuildOpmlListItem).ToArray());

    private static ListItemNode BuildOpmlListItem(XElement outline)
    {
        var label = outline.Attribute("text")?.Value ?? outline.Attribute("title")?.Value ?? string.Empty;
        var itemChildren = new List<BlockNode>();
        AppendOpmlLabelIfPresent(outline, label, itemChildren);
        AppendNote(outline, itemChildren);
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

    private static void AppendNote(XElement outline, List<BlockNode> itemChildren)
    {
        var note = outline.Attribute("_note")?.Value ?? string.Empty;
        itemChildren.AddRange(ParagraphPattern().Split(note).Where(static p => !string.IsNullOrWhiteSpace(p))
            .Select(static p => new ParagraphNode([new TextRunNode(p.Trim())])));
    }

    [GeneratedRegex(@"\r?\n\s*\n")]
    private static partial Regex ParagraphPattern();

    private static void AppendNestedOutlinesIfPresent(XElement outline, List<BlockNode> itemChildren)
    {
        var nested = outline.Elements("outline").ToList();
        if (nested.Count > 0)
        {
            itemChildren.Add(ParseOpmlOutlines(nested));
        }
    }

}
