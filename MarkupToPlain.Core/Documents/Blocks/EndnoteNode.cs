using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents an endnote associated with the document.</summary>
public sealed class EndnoteNode : DocumentNode
{
    /// <summary>Initializes a new <see cref="EndnoteNode"/>.</summary>
    public EndnoteNode(
        string label,
        IReadOnlyList<BlockNode> blocks,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(blocks);
        Label = label.Trim();
        Blocks = blocks.ToArray();
    }

    /// <summary>Gets the endnote label or marker.</summary>
    public string Label { get; }

    /// <summary>Gets the blocks belonging to this endnote.</summary>
    public IReadOnlyList<BlockNode> Blocks { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Blocks;
}
