using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents;

/// <summary>Represents a typed structured data value (for JSON, YAML, TOML, CSV, INI, Properties, and structured exports).</summary>
public sealed class StructuredValue
{
    private const string TrueLiteral = "true";
    private const string FalseLiteral = "false";

    private StructuredValue(
        StructuredValueKind kind,
        string? rawScalar,
        bool? boolValue,
        IReadOnlyList<StructuredValue>? arrayItems,
        IReadOnlyList<KeyValuePair<string, StructuredValue>>? objectEntries)
    {
        Kind = kind;
        RawScalar = rawScalar;
        BoolValue = boolValue;
        ArrayItems = arrayItems ?? Array.Empty<StructuredValue>();
        ObjectEntries = objectEntries ?? Array.Empty<KeyValuePair<string, StructuredValue>>();
    }

    /// <summary>Gets the structured value kind.</summary>
    public StructuredValueKind Kind { get; }

    /// <summary>Gets the scalar string or numeric literal representation when applicable.</summary>
    public string? RawScalar { get; }

    /// <summary>Gets the boolean value when <see cref="Kind"/> is <see cref="StructuredValueKind.Boolean"/>.</summary>
    public bool? BoolValue { get; }

    /// <summary>Gets ordered items when <see cref="Kind"/> is <see cref="StructuredValueKind.Array"/>.</summary>
    public IReadOnlyList<StructuredValue> ArrayItems { get; }

    /// <summary>Gets ordered key/value entries when <see cref="Kind"/> is <see cref="StructuredValueKind.Mapping"/>.</summary>
    public IReadOnlyList<KeyValuePair<string, StructuredValue>> ObjectEntries { get; }

    /// <summary>Gets a singleton null structured value.</summary>
    public static StructuredValue Null { get; } = new(StructuredValueKind.Null, null, null, null, null);

    /// <summary>Creates a boolean structured value.</summary>
    public static StructuredValue FromBoolean(bool value) =>
        new(StructuredValueKind.Boolean, value ? TrueLiteral : FalseLiteral, value, null, null);

    /// <summary>Creates a numeric structured value from its canonical lexical representation.</summary>
    public static StructuredValue FromNumber(string rawLiteral)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawLiteral);
        return new(StructuredValueKind.Number, rawLiteral.Trim(), null, null, null);
    }

    /// <summary>Creates a string structured value.</summary>
    public static StructuredValue FromString(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(StructuredValueKind.Text, value, null, null, null);
    }

    /// <summary>Creates an array structured value.</summary>
    public static StructuredValue FromArray(IEnumerable<StructuredValue> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return new(StructuredValueKind.Array, null, null, items.ToArray(), null);
    }

    /// <summary>Creates a mapping structured value preserving key insertion order.</summary>
    public static StructuredValue FromObject(IEnumerable<KeyValuePair<string, StructuredValue>> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return new(StructuredValueKind.Mapping, null, null, null, entries.ToArray());
    }
}
