namespace MarkupToPlain.Core.Formats;

/// <summary>Indicates how a format identifier was determined.</summary>
public enum FormatDetectionConfidence
{
    /// <summary>No format could be identified.</summary>
    Unknown = 0,

    /// <summary>Inferred solely from a file extension.</summary>
    Extension = 1,

    /// <summary>Matched a declared MIME media type.</summary>
    MediaType = 2,

    /// <summary>Matched by inspecting textual content patterns or root elements.</summary>
    Content = 3,

    /// <summary>Matched binary file signature / magic bytes or package manifest.</summary>
    Signature = 4,

    /// <summary>Explicitly specified by the caller.</summary>
    Explicit = 5
}
