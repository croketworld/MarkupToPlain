using System;
using System.Collections.Generic;

namespace MarkupToPlain.Core.Documents.Inline;

/// <summary>Represents plain unformatted text within an inline sequence.</summary>
public sealed class TextRunNode : InlineNode
{
    /// <summary>Initializes a new <see cref="TextRunNode"/>.</summary>
    public TextRunNode(
        string text,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
    }

    /// <summary>Gets the text content.</summary>
    public string Text { get; }
}
