using System;
using System.Collections.Generic;

namespace MarkupToPlain.Core.Documents.Inline;

/// <summary>Represents an inline mathematical expression preserved opaquely.</summary>
public sealed class InlineMathNode : InlineNode
{
    /// <summary>Initializes a new <see cref="InlineMathNode"/>.</summary>
    public InlineMathNode(
        string expression,
        string notation = "tex",
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentException.ThrowIfNullOrWhiteSpace(notation);
        Expression = expression;
        Notation = notation.Trim();
    }

    /// <summary>Gets the raw mathematical expression.</summary>
    public string Expression { get; }

    /// <summary>Gets the mathematical notation identifier (e.g. <c>tex</c> or <c>mathml</c>).</summary>
    public string Notation { get; }
}
