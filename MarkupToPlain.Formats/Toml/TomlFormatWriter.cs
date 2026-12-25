using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;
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
        var losses = StructuredData.EstimateTextLoss(document).ToList();
        var data = StructuredData.Get(document);
        AddLoss("NullValues", "TOML has no null values, so they are left out.", CountValues(data, static v => v.Kind == StructuredValueKind.Null));
        AddLoss("LargeNumbers", "Numbers with more digits than TOML allows are written as text.", CountValues(data, static v => v.Kind == StructuredValueKind.Number && ToNumber(v.RawScalar) is string));
        return new LossReport(losses);

        void AddLoss(string feature, string reason, int count)
        {
            if (count > 0)
            {
                losses.Add(new LossItem(feature, reason, count));
            }
        }
    }

    private static int CountValues(StructuredValue value, Func<StructuredValue, bool> condition) =>
        (condition(value) ? 1 : 0) + value.ArrayItems.Sum(i => CountValues(i, condition)) + value.ObjectEntries.Sum(e => CountValues(e.Value, condition));

    private static object ToNumber(string? raw)
    {
        if (long.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer))
        {
            return integer;
        }

        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number))
        {
            return raw ?? "0";
        }

        var isExact = !decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var exact) ||
            (decimal.TryParse(number.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var back) && back == exact);
        return isExact ? number : raw!;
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
        var data = StructuredData.Get(document);
        if (data.Kind == StructuredValueKind.Mapping)
        {
            PopulateTable(root, data);
        }
        else
        {
            root["value"] = ToTomlObject(data);
        }

        var toml = TomlSerializer.Serialize(root).ReplaceLineEndings("\n").Trim().Replace("\n[", "\n\n[", StringComparison.Ordinal);        var bytes = output.Encoding.GetBytes(toml);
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
            StructuredValueKind.Number => ToNumber(value.RawScalar),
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
