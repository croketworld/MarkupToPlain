using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;

namespace MarkupToPlain.Core.Formats;

/// <summary>Reads a specific format into the intermediate document model.</summary>
public interface IFormatReader
{
    /// <summary>Gets the format descriptor implemented by this reader.</summary>
    FormatDescriptor Descriptor { get; }

    /// <summary>Reads and parses <paramref name="input"/> into an intermediate document.</summary>
    Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default);
}
