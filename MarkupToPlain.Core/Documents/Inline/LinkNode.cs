using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents.Inline;

/// <summary>Represents a hyperlink inline node.</summary>
public sealed class LinkNode : InlineNode
{
    /// <summary>Initializes a new <see cref="LinkNode"/>.</summary>
    public LinkNode(
        string target,
        IReadOnlyList<InlineNode> inlines,
        string? title = null,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(inlines);
        Target = target.Trim();
        Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        Inlines = inlines.ToArray();
    }

    /// <summary>Gets the link destination target.</summary>
    public string Target { get; }

    /// <summary>Gets the optional link title.</summary>
    public string? Title { get; }

    /// <summary>Gets the visible inline label nodes.</summary>
    public IReadOnlyList<InlineNode> Inlines { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Inlines;
}
