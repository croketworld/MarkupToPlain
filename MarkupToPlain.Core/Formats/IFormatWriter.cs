using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;

namespace MarkupToPlain.Core.Formats;

/// <summary>Serializes an intermediate document into a target format.</summary>
public interface IFormatWriter
{
    /// <summary>Gets the target format descriptor produced by this writer.</summary>
    FormatDescriptor Descriptor { get; }

    /// <summary>Estimates known information loss before serializing <paramref name="document"/>.</summary>
    LossReport EstimateLoss(Document document, ConversionOptions options);

    /// <summary>Writes <paramref name="document"/> into <paramref name="output"/>.</summary>
    Task<FormatWriteResult> WriteAsync(
        Document document,
        FormatOutput output,
        ConversionOptions options,
        CancellationToken cancellationToken = default);
}
