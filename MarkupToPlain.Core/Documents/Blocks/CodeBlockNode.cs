using System;
using System.Collections.Generic;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents a preformatted or fenced code block.</summary>
public sealed class CodeBlockNode : BlockNode
{
    /// <summary>Initializes a new <see cref="CodeBlockNode"/>.</summary>
    public CodeBlockNode(
        string code,
        string? language = null,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(code);
        Code = code;
        Language = string.IsNullOrWhiteSpace(language) ? null : language.Trim();
    }

    /// <summary>Gets the raw code text.</summary>
    public string Code { get; }

    /// <summary>Gets the optional info string or language identifier.</summary>
    public string? Language { get; }
}
