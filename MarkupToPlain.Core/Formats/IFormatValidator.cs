using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;

namespace MarkupToPlain.Core.Formats;

/// <summary>Validates input syntax and structural safety rules for a format.</summary>
public interface IFormatValidator
{
    /// <summary>Gets the format identifier validated by this instance.</summary>
    FormatIdentifier FormatId { get; }

    /// <summary>Validates <paramref name="input"/> without requiring full conversion.</summary>
    Task<IReadOnlyList<Diagnostic>> ValidateAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default);
}
