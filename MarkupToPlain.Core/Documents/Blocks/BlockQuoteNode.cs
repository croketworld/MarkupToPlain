using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents a block quotation containing nested blocks.</summary>
public sealed class BlockQuoteNode : BlockNode
{
    /// <summary>Initializes a new <see cref="BlockQuoteNode"/>.</summary>
    public BlockQuoteNode(
        IReadOnlyList<BlockNode> children,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(children);
        Children = children.ToArray();
    }

    /// <summary>Gets the quoted child blocks.</summary>
    public IReadOnlyList<BlockNode> Children { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Children;
}
