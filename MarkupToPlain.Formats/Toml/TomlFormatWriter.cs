using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using Tomlyn;
using Tomlyn.Model;

namespace MarkupToPlain.Formats.Toml;

/// <summary>Serializes structured documents into TOML 1.0.</summary>
public sealed class TomlFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => TomlFormatReader.TomlDescriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        return LossReport.Empty;
    }

    /// <inheritdoc />
    public async Task<FormatWriteResult> WriteAsync(
        Document document,
        FormatOutput output,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var root = new TomlTable();
        if (document.StructuredData is { Kind: StructuredValueKind.Mapping } obj)
        {
            PopulateTable(root, obj);
        }
        else if (document.StructuredData is not null)
        {
            root["value"] = ToTomlObject(document.StructuredData);
        }

        var toml = TomlSerializer.Serialize(root).TrimEnd();
        var bytes = output.Encoding.GetBytes(toml);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, toml);
    }

    private static void PopulateTable(TomlTable table, StructuredValue obj)
    {
        for (var i = 0; i < obj.ObjectEntries.Count; i++)
        {
            AddTableEntry(table, obj.ObjectEntries[i].Key, obj.ObjectEntries[i].Value);
        }
    }

    private static void AddTableEntry(TomlTable table, string key, StructuredValue value)
    {
        if (value.Kind == StructuredValueKind.Null)
        {
            return;
        }

        table[key] = ToTomlObject(value);
    }

    private static object ToTomlObject(StructuredValue value) =>
        value.Kind switch
        {
            StructuredValueKind.Boolean => value.BoolValue ?? false,
            StructuredValueKind.Number => long.TryParse(value.RawScalar, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l)
                ? l
                : double.TryParse(value.RawScalar, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
                    ? d
                    : value.RawScalar ?? "0",
            StructuredValueKind.Text => value.RawScalar ?? string.Empty,
            StructuredValueKind.Mapping => BuildSubTable(value),
            StructuredValueKind.Array => BuildArray(value),
            _ => string.Empty
        };

    private static TomlTable BuildSubTable(StructuredValue obj)
    {
        var table = new TomlTable();
        PopulateTable(table, obj);
        return table;
    }

    private static TomlArray BuildArray(StructuredValue arr)
    {
        var tomlArray = new TomlArray();
        for (var i = 0; i < arr.ArrayItems.Count; i++)
        {
            AddArrayItem(tomlArray, arr.ArrayItems[i]);
        }

        return tomlArray;
    }

    private static void AddArrayItem(TomlArray tomlArray, StructuredValue item)
    {
        if (item.Kind == StructuredValueKind.Null)
        {
            return;
        }

        tomlArray.Add(ToTomlObject(item));
    }
}
