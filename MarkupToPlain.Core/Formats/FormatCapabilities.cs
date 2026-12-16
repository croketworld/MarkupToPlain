using System;

namespace MarkupToPlain.Core.Formats;

/// <summary>Describes supported operations for a document format.</summary>
[Flags]
public enum FormatCapabilities
{
    /// <summary>No capabilities declared.</summary>
    None = 0,

    /// <summary>Supports parsing into the intermediate document model.</summary>
    Read = 1 << 0,

    /// <summary>Supports serializing from the intermediate document model.</summary>
    Write = 1 << 1,

    /// <summary>Supports syntax or structural validation.</summary>
    Validate = 1 << 2,

    /// <summary>Supports plain-text extraction or cleanup.</summary>
    Clean = 1 << 3,

    /// <summary>Supports streaming processing without loading full documents in memory.</summary>
    Streaming = 1 << 4
}
