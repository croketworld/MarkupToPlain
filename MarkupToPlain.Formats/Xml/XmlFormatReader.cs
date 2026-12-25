using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Xml;

/// <summary>Reads and validates generic XML safely with DTD and external entities disabled.</summary>
public sealed class XmlFormatReader : IFormatReader, IFormatValidator
{
    private const long MaxEntityCharacters = 1024;

    /// <summary>Gets the canonical descriptor for generic XML.</summary>
    public static FormatDescriptor XmlDescriptor { get; } = new(
        new FormatIdentifier("xml"),
        "XML 1.0",
        FormatStatus.Stable,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Validate | FormatCapabilities.Clean,
        [".xml"],
        ["application/xml", "text/xml"],
        "W3C XML 1.0",
        "Safe XmlReader with DTD prohibited and external resolution disabled.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => XmlDescriptor;

    /// <inheritdoc />
    public FormatIdentifier FormatId => XmlDescriptor.Id;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var xmlText = await FormatInputTextReader.ReadTextAsync(input, options, cancellationToken).ConfigureAwait(false);
        var diagnostics = new List<Diagnostic>();
        var xdoc = TryParseXml(xmlText, options, diagnostics);
        if (xdoc is null || xdoc.Root is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        var blocks = new List<BlockNode>();
        ConvertElement(xdoc.Root, blocks, options, depth: 0);
        var structured = StructuredValue.FromObject([new KeyValuePair<string, StructuredValue>(xdoc.Root.Name.LocalName, ElementToStructured(xdoc.Root))]);
        var metadata = new DocumentMetadata(sourceFormat: XmlDescriptor.Id);
        return new FormatReadResult(new Document(blocks, metadata, structuredData: structured, source: xdoc), diagnostics);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Diagnostic>> ValidateAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        var readResult = await ReadAsync(input, options, cancellationToken).ConfigureAwait(false);
        if (readResult.Document is null)
        {
            return readResult.Diagnostics;
        }

        var allDiagnostics = new List<Diagnostic>(readResult.Diagnostics);
        allDiagnostics.AddRange(readResult.Document.ValidateLimits(options));
        return allDiagnostics;
    }

    internal static XDocument? TryParseXml(string xmlText, ConversionOptions options, ICollection<Diagnostic> diagnostics,
        bool ignoreDtd = false)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = ignoreDtd ? DtdProcessing.Ignore : DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = options.MaxInputBytes,
            MaxCharactersFromEntities = MaxEntityCharacters,
            IgnoreComments = !options.IncludeComments,
            IgnoreProcessingInstructions = true
        };

        using var stringReader = new StringReader(xmlText);
        using var xmlReader = XmlReader.Create(stringReader, settings);
        return LoadXDocument(xmlReader, diagnostics);
    }

    private static XDocument? LoadXDocument(XmlReader reader, ICollection<Diagnostic> diagnostics)
    {
        try
        {
            return XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException ex)
        {
            var isDtd = ex.Message.Contains("DTD", StringComparison.OrdinalIgnoreCase);
            var code = isDtd ? DiagnosticCodes.DtdBlocked : DiagnosticCodes.InvalidSyntax;
            var location = ex.LineNumber > 0 && ex.LinePosition > 0
                ? new DiagnosticLocation(ex.LineNumber, ex.LinePosition)
                : null;
            diagnostics.Add(new Diagnostic(code, DiagnosticSeverity.Error, ex.Message, location));
            return null;
        }
    }

    private static void ConvertElement(
        XElement element,
        List<BlockNode> output,
        ConversionOptions options,
        int depth)
    {
        if (depth > options.MaxDepth)
        {
            return;
        }

        var attrs = element.Attributes()
            .Select(static a => new DocumentProperty(a.Name.ToString(), a.Value))
            .ToArray();

        var childBlocks = new List<BlockNode>();
        var inlineRuns = new List<InlineNode>();

        foreach (var node in element.Nodes())
        {
            ProcessXmlNode(node, inlineRuns, childBlocks, options, depth);
        }

        FlushInlines(inlineRuns, childBlocks);
        if (childBlocks.Count > 0)
        {
            output.Add(new SectionNode(childBlocks, element.Name.LocalName, attributes: attrs));
        }
    }

    private static void ProcessXmlNode(
        XNode node,
        List<InlineNode> inlineRuns,
        List<BlockNode> childBlocks,
        ConversionOptions options,
        int depth)
    {
        switch (node)
        {
            case XText text when !string.IsNullOrWhiteSpace(text.Value):
                inlineRuns.Add(new TextRunNode(text.Value));
                break;
            case XComment comment when options.IncludeComments:
                FlushInlines(inlineRuns, childBlocks);
                childBlocks.Add(new UnknownNode("xml", "#comment", comment.Value));
                break;
            case XElement childElement:
                FlushInlines(inlineRuns, childBlocks);
                ConvertElement(childElement, childBlocks, options, depth + 1);
                break;
        }
    }

    private static void FlushInlines(List<InlineNode> inlines, List<BlockNode> blocks)
    {
        if (inlines.Count > 0)
        {
            blocks.Add(new ParagraphNode(inlines));
            inlines.Clear();
        }
    }

    internal static StructuredValue ElementToStructured(XElement element)
    {
        var entries = new List<KeyValuePair<string, StructuredValue>>();
        foreach (var attr in element.Attributes().Where(static a => !a.IsNamespaceDeclaration))
        {
            entries.Add(new KeyValuePair<string, StructuredValue>(string.Concat("@", attr.Name.LocalName), StructuredValue.FromString(attr.Value)));
        }

        var childElements = element.Elements().ToList();
        if (childElements.Count == 0)
        {
            return BuildLeafStructured(element, entries);
        }

        var ownText = string.Join(' ', element.Nodes().OfType<XText>().Select(static t => t.Value.Trim()).Where(static t => t.Length > 0));
        if (ownText.Length > 0)
        {
            entries.Add(new KeyValuePair<string, StructuredValue>("#text", StructuredValue.FromString(ownText)));
        }

        foreach (var group in childElements.GroupBy(static el => el.Name.LocalName, StringComparer.Ordinal))
        {
            var items = group.Select(ElementToStructured).ToList();
            entries.Add(new KeyValuePair<string, StructuredValue>(
                group.Key,
                items.Count == 1 ? items[0] : StructuredValue.FromArray(items)));
        }

        return StructuredValue.FromObject(entries);
    }

    private static StructuredValue BuildLeafStructured(
        XElement element,
        List<KeyValuePair<string, StructuredValue>> entries)
    {
        if (entries.Count == 0)
        {
            return StructuredValue.FromString(element.Value);
        }

        if (!string.IsNullOrEmpty(element.Value))
        {
            entries.Add(new KeyValuePair<string, StructuredValue>("#text", StructuredValue.FromString(element.Value)));
        }

        return StructuredValue.FromObject(entries);
    }
}
