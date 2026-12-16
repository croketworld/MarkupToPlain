using System.Collections.Generic;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents a thematic break or horizontal rule.</summary>
public sealed class ThematicBreakNode : BlockNode
{
    /// <summary>Initializes a new <see cref="ThematicBreakNode"/>.</summary>
    public ThematicBreakNode(string? id = null, IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
    }
}
