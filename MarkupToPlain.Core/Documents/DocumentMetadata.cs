using System;
using System.Collections.Generic;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Core.Documents;

/// <summary>Contains normalized document-level metadata extracted from a source file.</summary>
public sealed class DocumentMetadata
{
    /// <summary>Gets an empty metadata instance.</summary>
    public static DocumentMetadata Empty { get; } = new();

    /// <summary>Initializes a new <see cref="DocumentMetadata"/>.</summary>
    public DocumentMetadata(
        string? title = null,
        string? author = null,
        string? language = null,
        string? description = null,
        FormatIdentifier? sourceFormat = null,
        IReadOnlyDictionary<string, string>? customProperties = null,
        IReadOnlyList<ResourceReference>? resources = null)
    {
        Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        Author = string.IsNullOrWhiteSpace(author) ? null : author.Trim();
        Language = string.IsNullOrWhiteSpace(language) ? null : language.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        SourceFormat = sourceFormat;
        CustomProperties = customProperties ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Resources = resources ?? Array.Empty<ResourceReference>();
    }

    /// <summary>Gets the document title, if present.</summary>
    public string? Title { get; }

    /// <summary>Gets the document author or creator, if present.</summary>
    public string? Author { get; }

    /// <summary>Gets the BCP-47 or ISO language code, if present.</summary>
    public string? Language { get; }

    /// <summary>Gets the document summary or description, if present.</summary>
    public string? Description { get; }

    /// <summary>Gets the original source format identifier, if known.</summary>
    public FormatIdentifier? SourceFormat { get; }

    /// <summary>Gets additional metadata key/value pairs.</summary>
    public IReadOnlyDictionary<string, string> CustomProperties { get; }

    /// <summary>Gets non-executed resource references collected from the document.</summary>
    public IReadOnlyList<ResourceReference> Resources { get; }
}
