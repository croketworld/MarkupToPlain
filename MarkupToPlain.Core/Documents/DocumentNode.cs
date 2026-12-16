using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents;

/// <summary>Base type for all nodes in the MarkupToPlain intermediate document model.</summary>
public abstract class DocumentNode
{
    /// <summary>Initializes a new <see cref="DocumentNode"/>.</summary>
    protected DocumentNode(string? id = null, IReadOnlyList<DocumentProperty>? attributes = null)
    {
        Id = string.IsNullOrWhiteSpace(id) ? null : id.Trim();
        Attributes = attributes is null ? Array.Empty<DocumentProperty>() : attributes.ToArray();
    }

    /// <summary>Gets the optional logical node identifier.</summary>
    public string? Id { get; }

    /// <summary>Gets immutable properties preserved on this node.</summary>
    public IReadOnlyList<DocumentProperty> Attributes { get; }

    /// <summary>Enumerates immediate child nodes in document order.</summary>
    public virtual IEnumerable<DocumentNode> EnumerateChildren() => Array.Empty<DocumentNode>();

    /// <summary>Computes the maximum subtree depth rooted at this node.</summary>
    public int ComputeDepth()
    {
        var maxChild = 0;
        foreach (var child in EnumerateChildren())
        {
            maxChild = Math.Max(maxChild, child.ComputeDepth());
        }

        return 1 + maxChild;
    }

    /// <summary>Counts total nodes in the subtree rooted at this node.</summary>
    public int CountNodes()
    {
        var count = 1;
        foreach (var child in EnumerateChildren())
        {
            count += child.CountNodes();
        }

        return count;
    }
}
