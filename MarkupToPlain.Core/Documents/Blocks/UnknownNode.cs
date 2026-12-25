using System;
using System.Collections.Generic;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Preserves an unrecognized or format-specific construct as inert opaque data.</summary>
public sealed class UnknownNode : BlockNode
{
    /// <summary>Initializes a new <see cref="UnknownNode"/>.</summary>
    public UnknownNode(
        string originFormat,
        string elementName,
        string rawText,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(originFormat);
        ArgumentException.ThrowIfNullOrWhiteSpace(elementName);
        ArgumentNullException.ThrowIfNull(rawText);

        OriginFormat = originFormat.Trim();
        ElementName = elementName.Trim();
        RawText = rawText;
    }

    /// <summary>Gets the originating format identifier.</summary>
    public string OriginFormat { get; }

    /// <summary>Gets the original element, command, or construct name.</summary>
    public string ElementName { get; }

    /// <summary>Gets the preserved inert text payload.</summary>
    public string RawText { get; }
}
