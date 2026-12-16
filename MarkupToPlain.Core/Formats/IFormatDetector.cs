using System.Threading;
using System.Threading.Tasks;

namespace MarkupToPlain.Core.Formats;

/// <summary>Detects the format of an input source using explicit metadata, signatures, content, and extensions.</summary>
public interface IFormatDetector
{
    /// <summary>Inspects <paramref name="input"/> and determines its format.</summary>
    Task<FormatDetectionResult> DetectAsync(
        FormatInput input,
        CancellationToken cancellationToken = default);
}
