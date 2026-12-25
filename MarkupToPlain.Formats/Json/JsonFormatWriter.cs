using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Json;

/// <summary>Serializes an intermediate <see cref="Document"/> into JSON or JSON Lines.</summary>
public sealed partial class JsonFormatWriter : IFormatWriter
{
    private readonly FormatDescriptor _descriptor;
    private readonly bool _isJsonLines;

    /// <summary>Initializes a new <see cref="JsonFormatWriter"/>.</summary>
    public JsonFormatWriter(FormatDescriptor? descriptor = null, bool isJsonLines = false)
    {
        _descriptor = descriptor ?? (isJsonLines ? JsonFormatReader.JsonLinesDescriptor : JsonFormatReader.JsonDescriptor);
        _isJsonLines = isJsonLines;
    }

    /// <inheritdoc />
    public FormatDescriptor Descriptor => _descriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        return new LossReport([.. StructuredData.EstimateTextLoss(document)]);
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

        var json = _isJsonLines ? SerializeJsonLines(document) : Serialize(StructuredData.Get(document), options.IndentSize);
        var bytes = output.Encoding.GetBytes(json);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, json);
    }

    private static string SerializeJsonLines(Document document)
    {
        var data = StructuredData.Get(document);
        return data.Kind == StructuredValueKind.Array
            ? string.Join('\n', data.ArrayItems.Select(static item => Serialize(item, 0)))
            : Serialize(data, 0);
    }

    private static string Serialize(StructuredValue value, int indentSize)
    {
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Indented = indentSize > 0,
            IndentSize = Math.Clamp(indentSize, 0, 16),
            NewLine = "\n"
        });
        WriteStructuredValue(writer, value);
        writer.Flush();
        return Encoding.UTF8.GetString(stream.ToArray());
    }
    internal static void WriteStructuredValue(Utf8JsonWriter writer, StructuredValue value)
    {
        switch (value.Kind)
        {
            case StructuredValueKind.Null:
                writer.WriteNullValue();
                break;
            case StructuredValueKind.Boolean:
                writer.WriteBooleanValue(value.BoolValue ?? false);
                break;
            case StructuredValueKind.Number:
                WriteNumberValue(writer, value.RawScalar);
                break;
            case StructuredValueKind.Text:
                writer.WriteStringValue(value.RawScalar ?? string.Empty);
                break;
            case StructuredValueKind.Array:
                WriteArrayValue(writer, value.ArrayItems);
                break;
            case StructuredValueKind.Mapping:
                WriteObjectValue(writer, value.ObjectEntries);
                break;
        }
    }

    /// <summary>Numbers are copied as they are, so that none loses digits.</summary>
    private static void WriteNumberValue(Utf8JsonWriter writer, string? rawScalar)
    {
        if (rawScalar is not null && NumberPattern().IsMatch(rawScalar))
        {
            using var number = JsonDocument.Parse(rawScalar);
            number.RootElement.WriteTo(writer);
        }
        else if (decimal.TryParse(rawScalar, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            writer.WriteNumberValue(value);
        }
        else
        {
            writer.WriteStringValue(rawScalar ?? "0");
        }
    }
    private static void WriteArrayValue(Utf8JsonWriter writer, IReadOnlyList<StructuredValue> items)
    {
        writer.WriteStartArray();
        for (var i = 0; i < items.Count; i++)
        {
            WriteStructuredValue(writer, items[i]);
        }

        writer.WriteEndArray();
    }

    private static void WriteObjectValue(
        Utf8JsonWriter writer,
        IReadOnlyList<KeyValuePair<string, StructuredValue>> entries)
    {
        writer.WriteStartObject();
        for (var i = 0; i < entries.Count; i++)
        {
            writer.WritePropertyName(entries[i].Key);
            WriteStructuredValue(writer, entries[i].Value);
        }

        writer.WriteEndObject();
    }

    [GeneratedRegex(@"^-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();}
