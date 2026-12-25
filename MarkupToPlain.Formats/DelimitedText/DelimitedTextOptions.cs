using System;
using MarkupToPlain.Core.Conversion;

namespace MarkupToPlain.Formats.DelimitedText;

/// <summary>Configures delimiter and header behavior for delimited text tables.</summary>
public sealed class DelimitedTextOptions
{
    /// <summary>The name of the option with the separator of the columns, to read and to write.</summary>
    public const string DelimiterOption = "delimiter";

    /// <summary>The name of the option with a different separator for the file that is written.</summary>
    public const string OutputDelimiterOption = "output-delimiter";

    /// <summary>Gets or sets the field delimiter character.</summary>
    public char Delimiter { get; init; } = ',';

    /// <summary>Gets or sets whether the first record represents column headers.</summary>
    public bool HasHeaderRecord { get; init; } = true;

    /// <summary>Reads a separator written as a character or by its name: comma, semicolon, tab, or pipe.</summary>
    public static bool TryParseDelimiter(string? value, out char delimiter)
    {
        delimiter = value?.ToUpperInvariant() switch
        {
            "COMMA" => ',',
            "SEMICOLON" => ';',
            "TAB" or "\\T" => '\t',
            "PIPE" => '|',
            { Length: 1 } single when single[0] is not ('"' or '\r' or '\n') && !char.IsLetterOrDigit(single[0]) => single[0],
            _ => '\0'
        };
        return delimiter != '\0';
    }

    /// <summary>Gets the separator that the options of the conversion ask for, if any.</summary>
    internal static char? Requested(ConversionOptions options, string name)
    {
        if (!options.FormatOptions.TryGetValue(name, out var value))
        {
            return null;
        }

        return TryParseDelimiter(value, out var delimiter) ? delimiter : throw new ArgumentException($"'{value}' is not a valid value for '{name}'.", nameof(options));
    }
}