using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents a single item inside a <see cref="ListNode"/>.</summary>
public sealed class ListItemNode : DocumentNode
{
    /// <summary>Initializes a new <see cref="ListItemNode"/>.</summary>
    public ListItemNode(
        IReadOnlyList<BlockNode> children,
        bool? isChecked = null,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(children);
        Children = children.ToArray();
        IsChecked = isChecked;
    }

    /// <summary>Gets optional task-list completion state (<see langword="null"/> when not a task item).</summary>
    public bool? IsChecked { get; }

    /// <summary>Gets the child blocks contained in this list item.</summary>
    public IReadOnlyList<BlockNode> Children { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Children;
}
