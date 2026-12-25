using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.ReStructuredText;

/// <summary>Serializes an intermediate <see cref="Document"/> into reStructuredText.</summary>
public sealed class ReStructuredTextFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => ReStructuredTextFormatReader.RstDescriptor;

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

        var rendered = new ReStructuredTextRenderer(document, options).Render();
        await output.Stream.WriteAsync(output.Encoding.GetBytes(rendered), cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, rendered);
    }
}
