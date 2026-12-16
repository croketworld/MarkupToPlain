using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Json;

/// <summary>Reads JSON, JSONC, and JSON Lines (NDJSON) into typed <see cref="StructuredValue"/> and IR blocks.</summary>
public sealed class JsonFormatReader : IFormatReader, IFormatValidator
{
    private const int MaxJsonDepth = 1000;

    private readonly FormatDescriptor _descriptor;
    private readonly bool _isJsonLines;
    private readonly bool _allowComments;

    /// <summary>Gets the canonical descriptor for JSON.</summary>
    public static FormatDescriptor JsonDescriptor { get; } = new(
        new FormatIdentifier("json"),
        "JSON",
        FormatStatus.Stable,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Validate | FormatCapabilities.Clean,
        [".json"],
        ["application/json"],
        "RFC 8259",
        "Lossless typed StructuredValue mapping via System.Text.Json.");

    /// <summary>Gets the canonical descriptor for JSON Lines.</summary>
    public static FormatDescriptor JsonLinesDescriptor { get; } = new(
        new FormatIdentifier("jsonl"),
        "JSON Lines",
        FormatStatus.Stable,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean | FormatCapabilities.Streaming,
        [".jsonl", ".ndjson"],
        ["application/x-ndjson", "application/jsonl"],
        "JSON Lines / NDJSON",
        "Line-delimited sequence of JSON values.");

    /// <summary>Gets the canonical descriptor for JSONC.</summary>
    public static FormatDescriptor JsoncDescriptor { get; } = new(
        new FormatIdentifier("jsonc"),
        "JSON with Comments",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".jsonc"],
        ["application/json"],
        "JSONC",
        "JSON allowing single-line and block comments plus trailing commas.");

    /// <summary>Initializes a new <see cref="JsonFormatReader"/>.</summary>
    public JsonFormatReader(FormatDescriptor? descriptor = null, bool isJsonLines = false, bool allowComments = false)
    {
        _descriptor = descriptor ?? JsonDescriptor;
        _isJsonLines = isJsonLines;
        _allowComments = allowComments;
    }

    /// <inheritdoc />
    public FormatDescriptor Descriptor => _descriptor;

    /// <inheritdoc />
    public FormatIdentifier FormatId => _descriptor.Id;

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
        var docOptions = new JsonDocumentOptions
        {
            MaxDepth = Math.Min(options.MaxDepth, MaxJsonDepth),
            CommentHandling = _allowComments ? JsonCommentHandling.Skip : JsonCommentHandling.Disallow,
            AllowTrailingCommas = _allowComments
        };

        var structured = _isJsonLines
            ? ParseJsonLines(text, docOptions, diagnostics)
            : ParseSingleJson(text, docOptions, diagnostics);

        if (structured is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        var blocks = new List<BlockNode>();
        BuildReadableBlocks(structured, blocks);
        var metadata = new DocumentMetadata(sourceFormat: _descriptor.Id);
        return new FormatReadResult(new Document(blocks, metadata, structuredData: structured), diagnostics);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Diagnostic>> ValidateAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var result = await ReadAsync(input, options, cancellationToken).ConfigureAwait(false);
        if (result.Document is null)
        {
            return result.Diagnostics;
        }

        var allDiagnostics = new List<Diagnostic>(result.Diagnostics);
        allDiagnostics.AddRange(result.Document.ValidateLimits(options));
        return allDiagnostics;
    }

    private static StructuredValue? ParseSingleJson(string text, JsonDocumentOptions docOptions, List<Diagnostic> diagnostics)
    {
        using var parsed = TryParseJson(text, docOptions, diagnostics, lineNumber: null);
        return parsed is null ? null : ConvertElement(parsed.RootElement);
    }

    private static StructuredValue? ParseJsonLines(string text, JsonDocumentOptions docOptions, List<Diagnostic> diagnostics)
    {
        var items = new List<StructuredValue>();
        using var reader = new StringReader(text);
        var lineNo = 0;

        string? line;
        while ((line = reader.ReadLine()) is not null && TryAppendJsonLine(line, ++lineNo, docOptions, diagnostics, items))
        {
        }

        return line is null ? StructuredValue.FromArray(items) : null;
    }

    private static bool TryAppendJsonLine(
        string line,
        int lineNo,
        JsonDocumentOptions docOptions,
        List<Diagnostic> diagnostics,
        List<StructuredValue> items)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return true;
        }

        using var lineDoc = TryParseJson(line, docOptions, diagnostics, lineNo);
        if (lineDoc is null)
        {
            return false;
        }

        items.Add(ConvertElement(lineDoc.RootElement));
        return true;
    }

    private static JsonDocument? TryParseJson(
        string json,
        JsonDocumentOptions docOptions,
        List<Diagnostic> diagnostics,
        int? lineNumber)
    {
        try
        {
            return JsonDocument.Parse(json, docOptions);
        }
        catch (JsonException ex)
        {
            var effectiveLine = lineNumber ?? (ex.LineNumber.HasValue ? (int)ex.LineNumber.Value + 1 : null);
            var location = effectiveLine is >= 1 ? new DiagnosticLocation(effectiveLine) : null;
            diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, ex.Message, location));
            return null;
        }
    }

    internal static StructuredValue ConvertElement(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => StructuredValue.Null,
            JsonValueKind.True => StructuredValue.FromBoolean(true),
            JsonValueKind.False => StructuredValue.FromBoolean(false),
            JsonValueKind.Number => StructuredValue.FromNumber(element.GetRawText()),
            JsonValueKind.String => StructuredValue.FromString(element.GetString() ?? string.Empty),
            JsonValueKind.Array => ConvertArray(element),
            JsonValueKind.Object => ConvertObject(element),
            _ => StructuredValue.Null
        };

    private static StructuredValue ConvertArray(JsonElement array)
    {
        var items = new List<StructuredValue>(array.GetArrayLength());
        foreach (var item in array.EnumerateArray())
        {
            items.Add(ConvertElement(item));
        }

        return StructuredValue.FromArray(items);
    }

    private static StructuredValue ConvertObject(JsonElement obj)
    {
        var entries = new List<KeyValuePair<string, StructuredValue>>();
        foreach (var prop in obj.EnumerateObject())
        {
            entries.Add(new KeyValuePair<string, StructuredValue>(prop.Name, ConvertElement(prop.Value)));
        }

        return StructuredValue.FromObject(entries);
    }

    private static void BuildReadableBlocks(StructuredValue value, List<BlockNode> blocks)
    {
        switch (value.Kind)
        {
            case StructuredValueKind.Mapping:
                AppendObjectBlocks(value, blocks);
                break;
            case StructuredValueKind.Array:
                AppendArrayBlocks(value, blocks);
                break;
            case StructuredValueKind.Text:
            case StructuredValueKind.Number:
            case StructuredValueKind.Boolean:
                AppendScalarBlock(value, blocks);
                break;
        }
    }

    private static void AppendObjectBlocks(StructuredValue value, List<BlockNode> blocks)
    {
        for (var i = 0; i < value.ObjectEntries.Count; i++)
        {
            var entry = value.ObjectEntries[i];
            blocks.Add(new ParagraphNode([new TextRunNode(entry.Key)]));
            BuildReadableBlocks(entry.Value, blocks);
        }
    }

    private static void AppendArrayBlocks(StructuredValue value, List<BlockNode> blocks)
    {
        for (var i = 0; i < value.ArrayItems.Count; i++)
        {
            BuildReadableBlocks(value.ArrayItems[i], blocks);
        }
    }

    private static void AppendScalarBlock(StructuredValue value, List<BlockNode> blocks)
    {
        if (!string.IsNullOrEmpty(value.RawScalar))
        {
            blocks.Add(new ParagraphNode([new TextRunNode(value.RawScalar)]));
        }
    }
}
