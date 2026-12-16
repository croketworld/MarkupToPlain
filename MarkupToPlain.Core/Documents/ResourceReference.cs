using System;

namespace MarkupToPlain.Core.Documents;

/// <summary>Represents a non-executed external or embedded resource referenced by a document.</summary>
public sealed record ResourceReference
{
    /// <summary>Initializes a new <see cref="ResourceReference"/>.</summary>
    public ResourceReference(string kind, string target, string? mediaType = null, string? title = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(target);

        Kind = kind.Trim();
        Target = target.Trim();
        MediaType = string.IsNullOrWhiteSpace(mediaType) ? null : mediaType.Trim();
        Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
    }

    /// <summary>Gets the reference kind (for example <c>link</c>, <c>image</c>, or <c>attachment</c>).</summary>
    public string Kind { get; }

    /// <summary>Gets the target path or address string.</summary>
    public string Target { get; }

    /// <summary>Gets the optional media type.</summary>
    public string? MediaType { get; }

    /// <summary>Gets the optional title or label.</summary>
    public string? Title { get; }
}
