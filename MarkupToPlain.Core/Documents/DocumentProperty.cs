using System;

namespace MarkupToPlain.Core.Documents;

/// <summary>Represents an immutable metadata property attached to an intermediate document node.</summary>
public sealed record DocumentProperty
{
    /// <summary>Initializes a new <see cref="DocumentProperty"/>.</summary>
    public DocumentProperty(string name, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(value);

        Name = name.Trim();
        Value = value;
    }

    /// <summary>Gets the property name.</summary>
    public string Name { get; }

    /// <summary>Gets the property value.</summary>
    public string Value { get; }
}
