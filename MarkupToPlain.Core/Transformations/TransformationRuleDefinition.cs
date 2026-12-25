using System;
using System.Collections.Generic;

namespace MarkupToPlain.Core.Transformations;

/// <summary>Represents a single declarative rule inside a transformation profile.</summary>
public sealed record TransformationRuleDefinition
{
    /// <summary>Gets or sets the rule operation name (<c>drop-block</c>, <c>normalize-whitespace</c>, or <c>replace-text</c>).</summary>
    public string Operation { get; init; } = string.Empty;

    /// <summary>Gets or sets optional rule parameters.</summary>
    public IReadOnlyDictionary<string, string> Parameters { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
