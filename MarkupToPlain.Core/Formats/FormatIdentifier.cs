using System;
using System.Diagnostics.CodeAnalysis;

namespace MarkupToPlain.Core.Formats;

/// <summary>Represents a canonical, case-insensitive format identifier.</summary>
public readonly record struct FormatIdentifier
{
    /// <summary>Initializes a new <see cref="FormatIdentifier"/> from a canonical name.</summary>
    /// <param name="value">Canonical format name such as <c>HTML</c>, <c>MARKDOWN</c>, or <c>TXT</c>.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="value"/> is null, empty, or whitespace.</exception>
    public FormatIdentifier(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim().ToUpperInvariant();
    }

    /// <summary>Gets the canonical uppercase format identifier.</summary>
    public string Value { get; }

    /// <summary>Gets whether this identifier has a non-empty value.</summary>
    public bool IsEmpty => string.IsNullOrEmpty(Value);

    /// <summary>Parses a format identifier string.</summary>
    public static FormatIdentifier Parse(string value) => new(value);

    /// <summary>Attempts to parse a format identifier string.</summary>
    public static bool TryParse([NotNullWhen(true)] string? value, out FormatIdentifier identifier)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            identifier = default;
            return false;
        }

        identifier = new FormatIdentifier(value);
        return true;
    }

    /// <inheritdoc />
    public bool Equals(FormatIdentifier other) =>
        string.Equals(Value, other.Value, StringComparison.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() =>
        StringComparer.Ordinal.GetHashCode(Value ?? string.Empty);

    /// <inheritdoc />
    public override string ToString() => Value ?? string.Empty;
}
