using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;
using Tomlyn;
using Tomlyn.Model;

namespace MarkupToPlain.Formats.Toml;

/// <summary>Reads TOML 1.0 documents into <see cref="StructuredValue"/> and IR blocks using Tomlyn.</summary>
public sealed class TomlFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for TOML.</summary>
    public static FormatDescriptor TomlDescriptor { get; } = new(
        new FormatIdentifier("toml"),
        "TOML",
        FormatStatus.Stable,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".toml"],
        ["application/toml"],
        "TOML 1.0",
        "Parsed with Tomlyn into typed StructuredValue.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => TomlDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var text = await FormatInputTextReader.ReadTextAsync(input, options, cancellationToken).ConfigureAwait(false);
        var diagnostics = new List<Diagnostic>();
        var table = TryDeserializeToml(text, diagnostics);
        if (table is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        var structured = ConvertTomlObject(table);
        var blocks = DocumentContent.ToBlocks(structured);
        return new FormatReadResult(
            new Document(blocks, new DocumentMetadata(sourceFormat: TomlDescriptor.Id), structuredData: structured),
            diagnostics);
    }

    private static TomlTable? TryDeserializeToml(string text, List<Diagnostic> diagnostics)
    {
        try
        {
            return TomlSerializer.Deserialize<TomlTable>(text);
        }
        catch (TomlException ex)
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, ex.Message));
            return null;
        }
    }

    private static StructuredValue ConvertTomlObject(object? value) =>
        value switch
        {
            null => StructuredValue.Null,
            bool b => StructuredValue.FromBoolean(b),
            string s => StructuredValue.FromString(s),
            int i => StructuredValue.FromNumber(i.ToString(CultureInfo.InvariantCulture)),
            long l => StructuredValue.FromNumber(l.ToString(CultureInfo.InvariantCulture)),
            double d => StructuredValue.FromNumber(d.ToString(CultureInfo.InvariantCulture)),
            decimal m => StructuredValue.FromNumber(m.ToString(CultureInfo.InvariantCulture)),
            TomlDateTime dt => StructuredValue.FromString(dt.ToString()),
            TomlTable tbl => ConvertTable(tbl),
            TomlTableArray tblArray => ConvertTableArray(tblArray),
            TomlArray arr => ConvertArray(arr),
            _ => StructuredValue.FromString(value.ToString() ?? string.Empty)
        };

    private static StructuredValue ConvertTable(TomlTable table)
    {
        var entries = new List<KeyValuePair<string, StructuredValue>>(table.Count);
        foreach (var pair in table)
        {
            entries.Add(new KeyValuePair<string, StructuredValue>(pair.Key, ConvertTomlObject(pair.Value)));
        }

        return StructuredValue.FromObject(entries);
    }

    private static StructuredValue ConvertTableArray(TomlTableArray array)
    {
        var items = new List<StructuredValue>(array.Count);
        for (var i = 0; i < array.Count; i++)
        {
            items.Add(ConvertTable(array[i]));
        }

        return StructuredValue.FromArray(items);
    }

    private static StructuredValue ConvertArray(TomlArray array)
    {
        var items = new List<StructuredValue>(array.Count);
        for (var i = 0; i < array.Count; i++)
        {
            items.Add(ConvertTomlObject(array[i]));
        }

        return StructuredValue.FromArray(items);
    }

}
