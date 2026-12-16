namespace MarkupToPlain.Core.Conversion;

/// <summary>Represents the final status of a conversion operation.</summary>
public enum ConversionStatus
{
    /// <summary>Conversion completed without warnings or errors.</summary>
    Succeeded = 0,

    /// <summary>Conversion completed with non-fatal warnings or information-loss notices.</summary>
    SucceededWithWarnings = 1,

    /// <summary>Conversion was rejected because information loss exceeded the configured policy.</summary>
    RejectedByPolicy = 2,

    /// <summary>Conversion failed due to syntax, format, limit, or I/O errors.</summary>
    Failed = 3,

    /// <summary>Conversion was cancelled before completion.</summary>
    Cancelled = 4
}
