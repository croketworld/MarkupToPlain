using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Diagnostics;

namespace MarkupToPlain.Core.Formats;

/// <summary>Represents the outcome of format detection over an input source.</summary>
public sealed class FormatDetectionResult
{
    /// <summary>Initializes a new <see cref="FormatDetectionResult"/>.</summary>
    public FormatDetectionResult(
        FormatIdentifier? detectedFormat,
        FormatDetectionConfidence confidence,
        IReadOnlyList<FormatIdentifier>? candidates = null,
        IReadOnlyList<Diagnostic>? diagnostics = null)
    {
        DetectedFormat = detectedFormat;
        Confidence = confidence;
        Candidates = candidates is null ? Array.Empty<FormatIdentifier>() : candidates.ToArray();
        Diagnostics = diagnostics is null ? Array.Empty<Diagnostic>() : diagnostics.ToArray();
    }

    /// <summary>Gets the resolved format identifier, or <see langword="null"/> if unknown.</summary>
    public FormatIdentifier? DetectedFormat { get; }

    /// <summary>Gets the confidence source of the detection.</summary>
    public FormatDetectionConfidence Confidence { get; }

    /// <summary>Gets ordered candidate formats evaluated during detection.</summary>
    public IReadOnlyList<FormatIdentifier> Candidates { get; }

    /// <summary>Gets diagnostics describing conflicts, ambiguities, or unknown inputs.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
}
