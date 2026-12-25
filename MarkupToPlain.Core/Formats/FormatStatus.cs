namespace MarkupToPlain.Core.Formats;

/// <summary>Indicates the maturity level of support for a format.</summary>
public enum FormatStatus
{
    /// <summary>Early or incomplete support subject to change.</summary>
    Experimental = 0,

    /// <summary>Supports a documented subset of the format specification.</summary>
    Partial = 1,

    /// <summary>Covered by conformance and regression tests for its declared scope.</summary>
    Stable = 2,

    /// <summary>Deprecated or scheduled for removal.</summary>
    Retired = 3
}
