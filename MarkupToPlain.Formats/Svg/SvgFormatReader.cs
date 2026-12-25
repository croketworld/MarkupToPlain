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
using MarkupToPlain.Formats.Xml;

namespace MarkupToPlain.Formats.Svg;

/// <summary>Reads SVG graphics safely, extracting titles, descriptions, and text elements.</summary>
public sealed class SvgFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for SVG.</summary>
    public static FormatDescriptor SvgDescriptor { get; } = new(
        new FormatIdentifier("svg"),
        "SVG",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".svg"],
        ["image/svg+xml"],
        "W3C SVG 1.1 / 2",
        "Extracts title, desc, and text/tspan elements safely with DTD prohibited.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => SvgDescriptor;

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
        var xdoc = XmlFormatReader.TryParseXml(xmlText, options, diagnostics);
        if (xdoc is null || xdoc.Root is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        var blocks = new List<BlockNode>();
        var title = xdoc.Root.Descendants().FirstOrDefault(static e => e.Name.LocalName == "title")?.Value;
        var desc = xdoc.Root.Descendants().FirstOrDefault(static e => e.Name.LocalName == "desc")?.Value;

        if (!string.IsNullOrWhiteSpace(title))
        {
            blocks.Add(new HeadingNode(1, [new TextRunNode(title.Trim())]));
        }

        if (!string.IsNullOrWhiteSpace(desc))
        {
            blocks.Add(new ParagraphNode([new TextRunNode(desc.Trim())]));
        }

        blocks.AddRange(xdoc.Root
            .Descendants()
            .Where(static e => e.Name.LocalName == "text")
            .Select(static e => e.Value.Trim())
            .Where(static value => !string.IsNullOrEmpty(value))
            .Select(static value => new ParagraphNode([new TextRunNode(value)])));

        var metadata = new DocumentMetadata(title, description: desc, sourceFormat: SvgDescriptor.Id);
        var losses = new[] { new LossItem("VectorGeometry", "SVG paths, shapes, and styling are omitted in text extraction.") };
        return new FormatReadResult(new Document(blocks, metadata), diagnostics, losses);
    }
}
