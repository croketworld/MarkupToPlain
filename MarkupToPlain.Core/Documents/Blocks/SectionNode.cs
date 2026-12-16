using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents a logical document section or container grouping child blocks.</summary>
public sealed class SectionNode : BlockNode
{
    /// <summary>Initializes a new <see cref="SectionNode"/>.</summary>
    public SectionNode(
        IReadOnlyList<BlockNode> children,
        string? title = null,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(children);
        Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        Children = children.ToArray();
    }

    /// <summary>Gets the optional section title.</summary>
    public string? Title { get; }

    /// <summary>Gets the child blocks contained in this section.</summary>
    public IReadOnlyList<BlockNode> Children { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Children;
}
