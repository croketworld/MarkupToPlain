using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.OpenDocument.Text;

/// <summary>Reads OpenDocument Text (.odt, .ott) packages safely using the safe package reader.</summary>
public sealed class OpenDocumentTextReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for OpenDocument Text.</summary>
    public static FormatDescriptor OdtDescriptor { get; } = new(
        new FormatIdentifier("odt"),
        "OpenDocument Text (ODT / OTT)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".odt", ".ott"],
        ["application/vnd.oasis.opendocument.text", "application/vnd.oasis.opendocument.text-template"],
        "ODF 1.4 (compatible with 1.2/1.3)",
        "Extracts headings, paragraphs, lists, tables, links, image descriptions, footnotes, endnotes, and metadata without executing macros.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OdtDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        var (package, diagnostics) = await OpenDocumentPackage.LoadAsync(input, OdtDescriptor.Id, "text", options, cancellationToken).ConfigureAwait(false);
        if (package is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        var blocks = package.Body is null ? [] : package.Parser.ReadBlocks(package.Body);
        var document = new Document(blocks, package.Metadata, package.Parser.Footnotes, package.Parser.Endnotes);
        return new FormatReadResult(document, diagnostics, package.Losses);
    }
}