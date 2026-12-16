using System.Collections.Generic;

namespace MarkupToPlain.Core.Documents.Inline;

/// <summary>Base type for inline-level nodes in the intermediate document model.</summary>
public abstract class InlineNode : DocumentNode
{
    /// <summary>Initializes a new <see cref="InlineNode"/>.</summary>
    protected InlineNode(string? id = null, IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
    }
}
