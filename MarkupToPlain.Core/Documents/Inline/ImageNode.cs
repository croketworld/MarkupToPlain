using System;
using System.Collections.Generic;

namespace MarkupToPlain.Core.Documents.Inline;

/// <summary>Represents an image reference inline node.</summary>
public sealed class ImageNode : InlineNode
{
    /// <summary>Initializes a new <see cref="ImageNode"/>.</summary>
    public ImageNode(
        string source,
        string? alternativeText = null,
        string? title = null,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(source);
        Source = source.Trim();
        AlternativeText = string.IsNullOrWhiteSpace(alternativeText) ? null : alternativeText.Trim();
        Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
    }

    /// <summary>Gets the image source path or address.</summary>
    public string Source { get; }

    /// <summary>Gets the alternative text description, if provided.</summary>
    public string? AlternativeText { get; }

    /// <summary>Gets the optional title.</summary>
    public string? Title { get; }
}
