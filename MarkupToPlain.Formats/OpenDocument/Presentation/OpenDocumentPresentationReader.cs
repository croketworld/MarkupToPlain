using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;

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
        var (package, diagnostics) = await OpenDocumentPackage.LoadAsync(input, OdpDescriptor.Id, "presentation", options, cancellationToken).ConfigureAwait(false);
        if (package is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        var slides = new List<BlockNode>();
        var skippedNotes = 0;
        foreach (var page in package.Body?.Elements(OpenDocumentMetadataHelper.DrawNs + "page") ?? [])
        {
            var blocks = package.Parser.ReadBlocks(page);
            var notes = page.Element(OpenDocumentMetadataHelper.PresentationNs + "notes") is { } element ? package.Parser.ReadBlocks(element) : [];
            if (notes.Count > 0 && options.IncludeHiddenContent)
            {
                blocks.Add(new SectionNode(notes, "Speaker Notes"));
            }
            else if (notes.Count > 0)
            {
                skippedNotes++;
            }

            slides.Add(new SectionNode(blocks));
        }

        if (skippedNotes > 0)
        {
            package.Losses.Add(new LossItem("SpeakerNotes", "Speaker notes omitted because IncludeHiddenContent is false.", skippedNotes));
        }

        var document = new Document(slides, package.Metadata, package.Parser.Footnotes, package.Parser.Endnotes);
        return new FormatReadResult(document, diagnostics, package.Losses);
    }
}