using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Json;

/// <summary>Serializes an intermediate <see cref="Document"/> into JSON or JSON Lines.</summary>
public sealed class JsonFormatWriter : IFormatWriter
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

        var json = _isJsonLines ? SerializeJsonLines(document) : SerializeJson(document, options);
        var bytes = output.Encoding.GetBytes(json);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, json);
    }

    private static string SerializeJson(Document document, ConversionOptions options)
    {
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = options.IndentSize > 0 });
        WriteDocumentOrStructured(writer, document);
        writer.Flush();
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteDocumentOrStructured(Utf8JsonWriter writer, Document document)
    {
        if (document.StructuredData is not null)
        {
            WriteStructuredValue(writer, document.StructuredData);
            return;
        }

        WriteDocumentAsJson(writer, document);
    }

    private static string SerializeJsonLines(Document document)
    {
        if (document.StructuredData is not { Kind: StructuredValueKind.Array } arrayVal)
        {
            return SerializeJson(document, new ConversionOptions { IndentSize = 0 });
        }

        var sb = new StringBuilder();
        for (var i = 0; i < arrayVal.ArrayItems.Count; i++)
        {
            sb.AppendLine(SerializeSingleJsonLine(arrayVal.ArrayItems[i]));
        }

        return sb.ToString().TrimEnd();
    }

    private static string SerializeSingleJsonLine(StructuredValue item)
    {
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false });
        WriteStructuredValue(writer, item);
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

    private static void WriteNumberValue(Utf8JsonWriter writer, string? rawScalar)
    {
        if (decimal.TryParse(rawScalar, NumberStyles.Float, CultureInfo.InvariantCulture, out var dec))
        {
            writer.WriteNumberValue(dec);
            return;
        }

        if (double.TryParse(rawScalar, NumberStyles.Float, CultureInfo.InvariantCulture, out var dbl))
        {
            writer.WriteNumberValue(dbl);
            return;
        }

        writer.WriteStringValue(rawScalar ?? "0");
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

    private static void WriteDocumentAsJson(Utf8JsonWriter writer, Document document)
    {
        writer.WriteStartObject();
        writer.WriteStartObject("metadata");
        WriteOptionalMetadataField(writer, "title", document.Metadata.Title);
        WriteOptionalMetadataField(writer, "author", document.Metadata.Author);
        WriteOptionalMetadataField(writer, "language", document.Metadata.Language);
        writer.WriteEndObject();

        writer.WriteStartArray("blocks");
        for (var i = 0; i < document.Blocks.Count; i++)
        {
            WriteBlockJson(writer, document.Blocks[i]);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteOptionalMetadataField(Utf8JsonWriter writer, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            writer.WriteString(key, value);
        }
    }

    private static void WriteBlockJson(Utf8JsonWriter writer, BlockNode block)
    {
        writer.WriteStartObject();
        switch (block)
        {
            case HeadingNode heading:
                writer.WriteString("type", "heading");
                writer.WriteNumber("level", heading.Level);
                writer.WriteString("text", FlattenInlines(heading.Inlines));
                break;
            case ParagraphNode paragraph:
                writer.WriteString("type", "paragraph");
                writer.WriteString("text", FlattenInlines(paragraph.Inlines));
                break;
            case CodeBlockNode code:
                WriteCodeBlockJson(writer, code);
                break;
            case ListNode list:
                WriteListJson(writer, list);
                break;
            case TableNode table:
                WriteTableJson(writer, table);
                break;
            case SectionNode section:
                WriteChildrenArrayJson(writer, "section", section.Children);
                break;
            case BlockQuoteNode quote:
                WriteChildrenArrayJson(writer, "blockquote", quote.Children);
                break;
            default:
                writer.WriteString("type", block.GetType().Name);
                break;
        }

        writer.WriteEndObject();
    }

    private static void WriteCodeBlockJson(Utf8JsonWriter writer, CodeBlockNode code)
    {
        writer.WriteString("type", "code");
        if (code.Language is not null)
        {
            writer.WriteString("language", code.Language);
        }

        writer.WriteString("code", code.Code);
    }

    private static void WriteListJson(Utf8JsonWriter writer, ListNode list)
    {
        writer.WriteString("type", "list");
        writer.WriteBoolean("ordered", list.IsOrdered);
        writer.WriteStartArray("items");
        for (var i = 0; i < list.Items.Count; i++)
        {
            WriteListItemJson(writer, list.Items[i]);
        }

        writer.WriteEndArray();
    }

    private static void WriteListItemJson(Utf8JsonWriter writer, ListItemNode item)
    {
        writer.WriteStartArray();
        for (var c = 0; c < item.Children.Count; c++)
        {
            WriteBlockJson(writer, item.Children[c]);
        }

        writer.WriteEndArray();
    }

    private static void WriteTableJson(Utf8JsonWriter writer, TableNode table)
    {
        writer.WriteString("type", "table");
        writer.WriteStartArray("rows");
        for (var r = 0; r < table.Rows.Count; r++)
        {
            WriteTableRowJson(writer, table.Rows[r]);
        }

        writer.WriteEndArray();
    }

    private static void WriteTableRowJson(Utf8JsonWriter writer, TableRowNode row)
    {
        writer.WriteStartArray();
        for (var c = 0; c < row.Cells.Count; c++)
        {
            WriteTableCellJson(writer, row.Cells[c]);
        }

        writer.WriteEndArray();
    }

    private static void WriteTableCellJson(Utf8JsonWriter writer, TableCellNode cell)
    {
        writer.WriteStartArray();
        for (var b = 0; b < cell.Blocks.Count; b++)
        {
            WriteBlockJson(writer, cell.Blocks[b]);
        }

        writer.WriteEndArray();
    }

    private static void WriteChildrenArrayJson(Utf8JsonWriter writer, string typeName, IReadOnlyList<BlockNode> children)
    {
        writer.WriteString("type", typeName);
        writer.WriteStartArray("children");
        for (var i = 0; i < children.Count; i++)
        {
            WriteBlockJson(writer, children[i]);
        }

        writer.WriteEndArray();
    }

    private static string FlattenInlines(IReadOnlyList<InlineNode> inlines)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < inlines.Count; i++)
        {
            AppendFlattenedInline(sb, inlines[i]);
        }

        return sb.ToString();
    }

    private static void AppendFlattenedInline(StringBuilder sb, InlineNode inline)
    {
        switch (inline)
        {
            case TextRunNode text:
                sb.Append(text.Text);
                break;
            case EmphasisNode em:
                sb.Append(FlattenInlines(em.Inlines));
                break;
            case StrongNode strong:
                sb.Append(FlattenInlines(strong.Inlines));
                break;
            case CodeSpanNode code:
                sb.Append(code.Code);
                break;
            case LinkNode link:
                sb.Append(FlattenInlines(link.Inlines));
                break;
            case ImageNode img:
                sb.Append(img.AlternativeText ?? string.Empty);
                break;
            case InlineMathNode math:
                sb.Append(math.Expression);
                break;
            case LineBreakNode:
                sb.Append(' ');
                break;
        }
    }
}
