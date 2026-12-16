using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Xml;

namespace MarkupToPlain.Formats.MathMl;

/// <summary>Reads MathML XML safely while preserving mathematical structure as <see cref="InlineMathNode"/>.</summary>
public sealed class MathMlFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for MathML.</summary>
    public static FormatDescriptor MathMlDescriptor { get; } = new(
        new FormatIdentifier("mathml"),
        "MathML",
        FormatStatus.Partial,
        FormatCapabilities.Read,
        [".mml", ".mathml"],
        ["application/mathml+xml"],
        "W3C MathML 3",
        "Preserves MathML notation opaquely inside InlineMathNode without lossy flattening.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => MathMlDescriptor;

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

        var expression = xdoc.Root.ToString();
        var doc = new Document(
            [new ParagraphNode([new InlineMathNode(expression, "mathml")])],
            new DocumentMetadata(sourceFormat: MathMlDescriptor.Id));
        return new FormatReadResult(doc, diagnostics);
    }
}
