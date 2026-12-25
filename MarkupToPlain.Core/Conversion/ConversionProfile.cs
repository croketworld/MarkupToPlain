namespace MarkupToPlain.Core.Conversion;

/// <summary>Defines standard plain-text rendering profiles.</summary>
public enum ConversionProfile
{
    /// <summary>Human-readable text with clear block separation.</summary>
    Readable = 0,

    /// <summary>Text that preserves structural labels such as headings, lists, and link targets.</summary>
    Accessible = 1,

    /// <summary>Minimal spacing and compact output.</summary>
    Compact = 2,

    /// <summary>Maximum preservation of source text and line breaks.</summary>
    Verbatim = 3
}
