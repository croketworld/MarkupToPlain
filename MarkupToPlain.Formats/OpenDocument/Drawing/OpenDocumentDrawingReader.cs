using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.OpenDocument.Text;
using MarkupToPlain.Formats.Packages;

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
        "Extracts drawing page names, shape text, SVG titles, and descriptions. Vector geometry and styles are omitted.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OdgDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var (package, diagnostics) = await SafePackageReader
            .OpenAsync(input.Stream, options.MaxInputBytes, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var diagList = new List<Diagnostic>(diagnostics);

        if (package is null)
        {
            return new FormatReadResult(null, diagList);
        }

        using var ownedPackage = package;
        var contentDoc = await ownedPackage
            .ReadEntryXmlAsync("content.xml", options, diagList, cancellationToken)
            .ConfigureAwait(false);
        if (contentDoc?.Root is null)
        {
            EnsureMissingContentDiagnostic(diagList);
            return new FormatReadResult(null, diagList);
        }

        var metadata = await OpenDocumentMetadataHelper
            .ReadMetadataAsync(ownedPackage, OdgDescriptor.Id, options, diagList, cancellationToken)
            .ConfigureAwait(false);

        var drawingBody = contentDoc.Root
            .Element(OpenDocumentMetadataHelper.OfficeNs + "body")?
            .Element(OpenDocumentMetadataHelper.OfficeNs + "drawing");

        var blocks = new List<BlockNode>();
        var footnotes = new List<FootnoteNode>();
        var endnotes = new List<EndnoteNode>();
        ExtractDrawingPages(drawingBody, blocks, footnotes, endnotes, options);

        List<LossItem> losses =
        [
            new("VectorGeometry", "ODG vector geometry, coordinates, and visual styling are omitted during textual extraction.", Math.Max(1, blocks.Count))
        ];

        return new FormatReadResult(new Document(blocks, metadata, footnotes, endnotes), diagList, losses);
    }

    private static void EnsureMissingContentDiagnostic(List<Diagnostic> diagnostics)
    {
        if (!diagnostics.Any(static d => d.Severity == DiagnosticSeverity.Error))
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, "ODG package is missing 'content.xml'."));
        }
    }

    private static void ExtractDrawingPages(
        System.Xml.Linq.XElement? drawingBody,
        List<BlockNode> blocks,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options)
    {
        if (drawingBody is null)
        {
            return;
        }

        var pageIndex = 0;
        foreach (var page in drawingBody.Elements(OpenDocumentMetadataHelper.DrawNs + "page"))
        {
            pageIndex++;
            var pageName = page.Attribute(OpenDocumentMetadataHelper.DrawNs + "name")?.Value
                ?? $"Page {pageIndex.ToString(CultureInfo.InvariantCulture)}";
            var pageBlocks = new List<BlockNode>();
            OpenDocumentTextReader.ExtractContainerBlocks(page, pageBlocks, footnotes, endnotes, options, depth: 0);
            blocks.Add(new SectionNode(pageBlocks, pageName));
        }
    }
}
