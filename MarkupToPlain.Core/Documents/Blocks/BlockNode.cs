using System.Collections.Generic;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Base type for block-level nodes in the intermediate document model.</summary>
public abstract class BlockNode : DocumentNode
{
    /// <summary>Initializes a new <see cref="BlockNode"/>.</summary>
    protected BlockNode(string? id = null, IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
    }
}
