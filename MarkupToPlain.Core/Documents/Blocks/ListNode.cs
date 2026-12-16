using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents an ordered or unordered list block.</summary>
public sealed class ListNode : BlockNode
{
    /// <summary>Initializes a new <see cref="ListNode"/>.</summary>
    public ListNode(
        bool isOrdered,
        IReadOnlyList<ListItemNode> items,
        int startNumber = 1,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        if (startNumber < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(startNumber), startNumber, "StartNumber must be non-negative.");
        }

        ArgumentNullException.ThrowIfNull(items);
        IsOrdered = isOrdered;
        StartNumber = startNumber;
        Items = items.ToArray();
    }

    /// <summary>Gets whether the list is ordered.</summary>
    public bool IsOrdered { get; }

    /// <summary>Gets the starting item number for ordered lists.</summary>
    public int StartNumber { get; }

    /// <summary>Gets the ordered collection of list items.</summary>
    public IReadOnlyList<ListItemNode> Items { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Items;
}
