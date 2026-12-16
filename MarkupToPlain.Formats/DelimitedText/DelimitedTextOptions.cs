namespace MarkupToPlain.Formats.DelimitedText;

/// <summary>Configures delimiter and header behavior for delimited text tables.</summary>
public sealed class DelimitedTextOptions
{
    /// <summary>Gets or sets the field delimiter character.</summary>
    public char Delimiter { get; init; } = ',';

    /// <summary>Gets or sets whether the first record represents column headers.</summary>
    public bool HasHeaderRecord { get; init; } = true;
}
