using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.OpenDocument.Drawing;

/// <summary>Reads OpenDocument Drawing (.odg, .otg) packages with explicit partial coverage for embedded text and descriptions.</summary>
public sealed class OpenDocumentDrawingReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for OpenDocument Drawing.</summary>
    public static FormatDescriptor OdgDescriptor { get; } = new(
        new FormatIdentifier("odg"),
        "OpenDocument Drawing (ODG / OTG)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".odg", ".otg"],
        ["application/vnd.oasis.opendocument.graphics", "application/vnd.oasis.opendocument.graphics-template"],
        "ODF 1.4 Graphics subset",
        "Reads the text of shapes, lists, and tables, and the description of pictures. Vector geometry and styles are omitted.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OdgDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        var (package, diagnostics) = await OpenDocumentPackage.LoadAsync(input, OdgDescriptor.Id, "drawing", options, cancellationToken).ConfigureAwait(false);
        if (package is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        var pages = package.Body?.Elements(OpenDocumentMetadataHelper.DrawNs + "page")
            .Select(page => new SectionNode(package.Parser.ReadBlocks(page))).ToArray() ?? [];
        package.Losses.Add(new LossItem(
            "VectorGeometry",
            "ODG vector geometry, coordinates, and visual styling are omitted during textual extraction.",
            Math.Max(1, pages.Length)));
        var document = new Document(pages, package.Metadata, package.Parser.Footnotes, package.Parser.Endnotes);
        return new FormatReadResult(document, diagnostics, package.Losses);
    }
}