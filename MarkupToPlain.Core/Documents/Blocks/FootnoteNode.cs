using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents a footnote referenced by the document body.</summary>
public sealed class FootnoteNode : DocumentNode
{
    /// <summary>Initializes a new <see cref="FootnoteNode"/>.</summary>
    public FootnoteNode(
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

    /// <summary>Gets the footnote label or marker.</summary>
    public string Label { get; }

    /// <summary>Gets the blocks belonging to this footnote.</summary>
    public IReadOnlyList<BlockNode> Blocks { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Blocks;
}
