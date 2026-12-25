namespace MarkupToPlain.Core.Documents;

/// <summary>Represents the kind of a typed structured data node.</summary>
public enum StructuredValueKind
{
    /// <summary>Null value.</summary>
    Null = 0,

    /// <summary>Boolean value.</summary>
    Boolean = 1,

    /// <summary>Numeric value stored with canonical string/decimal/double fidelity.</summary>
    Number = 2,

    /// <summary>Text string value.</summary>
    Text = 3,

    /// <summary>Ordered sequence of structured values.</summary>
    Array = 4,

    /// <summary>Ordered mapping of string keys to structured values.</summary>
    Mapping = 5
}
