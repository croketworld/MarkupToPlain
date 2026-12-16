using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents.Inline;

/// <summary>Represents emphasized inline content.</summary>
public sealed class EmphasisNode : InlineNode
{
    /// <summary>Initializes a new <see cref="EmphasisNode"/>.</summary>
    public EmphasisNode(
        IReadOnlyList<InlineNode> inlines,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(inlines);
        Inlines = inlines.ToArray();
    }

    /// <summary>Gets the nested inline nodes.</summary>
    public IReadOnlyList<InlineNode> Inlines { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Inlines;
}
