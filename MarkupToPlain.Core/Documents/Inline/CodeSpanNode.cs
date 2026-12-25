using System;
using System.Collections.Generic;

namespace MarkupToPlain.Core.Documents.Inline;

/// <summary>Represents an inline code span.</summary>
public sealed class CodeSpanNode : InlineNode
{
    /// <summary>Initializes a new <see cref="CodeSpanNode"/>.</summary>
    public CodeSpanNode(
        string code,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(code);
        Code = code;
    }

    /// <summary>Gets the raw inline code text.</summary>
    public string Code { get; }
}
