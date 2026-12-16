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

namespace MarkupToPlain.Formats.OpenDocument.Presentation;

/// <summary>Reads OpenDocument Presentation (.odp, .otp) slides, text boxes, lists, tables, and speaker notes safely.</summary>
public sealed class OpenDocumentPresentationReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for OpenDocument Presentation.</summary>
    public static FormatDescriptor OdpDescriptor { get; } = new(
        new FormatIdentifier("odp"),
        "OpenDocument Presentation (ODP / OTP)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".odp", ".otp"],
        ["application/vnd.oasis.opendocument.presentation", "application/vnd.oasis.opendocument.presentation-template"],
        "ODF 1.4 Presentation subset",
        "Extracts ordered slides, titles, text frames, lists, tables, image descriptions, and speaker notes (with IncludeHiddenContent) without executing scripts or macros.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OdpDescriptor;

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
            .ReadMetadataAsync(ownedPackage, OdpDescriptor.Id, options, diagList, cancellationToken)
            .ConfigureAwait(false);

        var presentation = contentDoc.Root
            .Element(OpenDocumentMetadataHelper.OfficeNs + "body")?
            .Element(OpenDocumentMetadataHelper.OfficeNs + "presentation");

        var blocks = new List<BlockNode>();
        var footnotes = new List<FootnoteNode>();
        var endnotes = new List<EndnoteNode>();
        var skippedSpeakerNotes = ExtractPresentationSlides(presentation, blocks, footnotes, endnotes, options);

        var losses = new List<LossItem>();
        if (skippedSpeakerNotes > 0)
        {
            losses.Add(new LossItem("SpeakerNotes", "Speaker notes omitted because IncludeHiddenContent is false.", skippedSpeakerNotes));
        }

        return new FormatReadResult(new Document(blocks, metadata, footnotes, endnotes), diagList, losses);
    }

    private static void EnsureMissingContentDiagnostic(List<Diagnostic> diagnostics)
    {
        if (!diagnostics.Any(static d => d.Severity == DiagnosticSeverity.Error))
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, "ODP package is missing 'content.xml'."));
        }
    }

    private static int ExtractPresentationSlides(
        System.Xml.Linq.XElement? presentation,
        List<BlockNode> blocks,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options)
    {
        if (presentation is null)
        {
            return 0;
        }

        var slideIndex = 0;
        var skippedSpeakerNotes = 0;
        foreach (var page in presentation.Elements(OpenDocumentMetadataHelper.DrawNs + "page"))
        {
            slideIndex++;
            skippedSpeakerNotes += ExtractSingleSlide(page, slideIndex, blocks, footnotes, endnotes, options);
        }

        return skippedSpeakerNotes;
    }

    private static int ExtractSingleSlide(
        System.Xml.Linq.XElement page,
        int slideIndex,
        List<BlockNode> blocks,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options)
    {
        var slideName = page.Attribute(OpenDocumentMetadataHelper.DrawNs + "name")?.Value
            ?? $"Slide {slideIndex.ToString(CultureInfo.InvariantCulture)}";

        var slideBlocks = new List<BlockNode>();
        OpenDocumentTextReader.ExtractContainerBlocks(page, slideBlocks, footnotes, endnotes, options, depth: 0);
        var skipped = ExtractSpeakerNotes(page, slideBlocks, footnotes, endnotes, options);
        blocks.Add(new SectionNode(slideBlocks, slideName));
        return skipped;
    }

    private static int ExtractSpeakerNotes(
        System.Xml.Linq.XElement page,
        List<BlockNode> slideBlocks,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options)
    {
        var notesElement = page.Element(OpenDocumentMetadataHelper.PresentationNs + "notes");
        if (notesElement is null)
        {
            return 0;
        }

        var noteBlocks = new List<BlockNode>();
        OpenDocumentTextReader.ExtractContainerBlocks(notesElement, noteBlocks, footnotes, endnotes, options, depth: 1);
        if (noteBlocks.Count == 0)
        {
            return 0;
        }

        if (!options.IncludeHiddenContent)
        {
            return 1;
        }

        slideBlocks.Add(new SectionNode(noteBlocks, "Speaker Notes"));
        return 0;
    }
}
