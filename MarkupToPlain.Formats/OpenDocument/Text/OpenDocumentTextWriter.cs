using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.OpenDocument.Text;

/// <summary>Serializes an intermediate <see cref="Document"/> into an OpenDocument Text (.odt) package.</summary>
public sealed class OpenDocumentTextWriter : IFormatWriter
{
    private const string OdtMimeType = "application/vnd.oasis.opendocument.text";

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OpenDocumentTextReader.OdtDescriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        return new LossReport([.. StructuredData.EstimateDataLoss(document)]);
    }

    /// <inheritdoc />
    public async Task<FormatWriteResult> WriteAsync(
        Document document,
        FormatOutput output,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var body = new OpenDocumentTextBuilder(document, options).Build(DocumentContent.GetBlocks(document));
        var content = OpenDocumentXml.Content("text", body, OpenDocumentXml.ContentStyles());
        await OpenDocumentMetadataHelper
            .WriteOdfPackageAsync(output.Stream, OdtMimeType, content, document.Metadata, cancellationToken, OpenDocumentXml.TextStyles())
            .ConfigureAwait(false);
        return new FormatWriteResult(true);
    }
}