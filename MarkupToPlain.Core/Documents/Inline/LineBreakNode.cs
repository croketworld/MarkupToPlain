using System.Collections.Generic;

namespace MarkupToPlain.Core.Documents.Inline;

/// <summary>Represents a soft or hard line break inside inline content.</summary>
public sealed class LineBreakNode : InlineNode
{
    /// <summary>Initializes a new <see cref="LineBreakNode"/>.</summary>
    public LineBreakNode(
        bool isHard = false,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        IsHard = isHard;
    }

    /// <summary>Gets whether the break is an explicit hard line break.</summary>
    public bool IsHard { get; }
}
