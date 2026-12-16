using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents a paragraph block composed of inline nodes.</summary>
public sealed class ParagraphNode : BlockNode
{
    /// <summary>Initializes a new <see cref="ParagraphNode"/>.</summary>
    public ParagraphNode(
        IReadOnlyList<InlineNode> inlines,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(inlines);
        Inlines = inlines.ToArray();
    }

    /// <summary>Gets the inline nodes within the paragraph.</summary>
    public IReadOnlyList<InlineNode> Inlines { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Inlines;
}
