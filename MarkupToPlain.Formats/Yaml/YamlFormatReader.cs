using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MarkupToPlain.Formats.Yaml;

/// <summary>Reads YAML 1.2 documents safely with depth and alias-expansion limits.</summary>
public sealed class YamlFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for YAML.</summary>
    public static FormatDescriptor YamlDescriptor { get; } = new(
        new FormatIdentifier("yaml"),
        "YAML 1.2",
        FormatStatus.Stable,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".yaml", ".yml"],
        ["application/yaml", "text/yaml", "application/x-yaml"],
        "YAML 1.2",
        "Parsed with YamlDotNet representation model with depth and node-expansion limits.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => YamlDescriptor;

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
        var stream = new YamlStream { MaxDepth = options.MaxDepth };

        if (!TryLoadYaml(stream, text, diagnostics))
        {
            return new FormatReadResult(null, diagnostics);
        }

        if (stream.Documents.Count == 0)
        {
            return new FormatReadResult(
                new Document([], new DocumentMetadata(sourceFormat: YamlDescriptor.Id), structuredData: StructuredValue.Null),
                diagnostics);
        }

        var losses = new List<LossItem>();
        if (stream.Documents.Count > 1)
        {
            losses.Add(new LossItem("MultiDocumentYaml", "Multiple YAML documents combined into a top-level array.", stream.Documents.Count));
        }

        var visitedNodes = 0;
        var structured = ConvertDocuments(stream.Documents, options, ref visitedNodes, diagnostics);
        if (HasFatalError(diagnostics))
        {
            return new FormatReadResult(null, diagnostics, losses);
        }

        var blocks = new List<BlockNode>();
        BuildBlocks(structured, blocks);
        return new FormatReadResult(
            new Document(blocks, new DocumentMetadata(sourceFormat: YamlDescriptor.Id), structuredData: structured),
            diagnostics,
            losses);
    }

    private static StructuredValue ConvertDocuments(
        IList<YamlDocument> documents,
        ConversionOptions options,
        ref int visitedNodes,
        List<Diagnostic> diagnostics)
    {
        if (documents.Count == 1)
        {
            return ConvertNode(documents[0].RootNode, options, ref visitedNodes, diagnostics);
        }

        var docs = new List<StructuredValue>(documents.Count);
        for (var i = 0; i < documents.Count; i++)
        {
            docs.Add(ConvertNode(documents[i].RootNode, options, ref visitedNodes, diagnostics));
        }

        return StructuredValue.FromArray(docs);
    }

    private static bool TryLoadYaml(YamlStream stream, string text, List<Diagnostic> diagnostics)
    {
        using var reader = new StringReader(text);
        return LoadStream(stream, reader, diagnostics);
    }

    private static bool LoadStream(YamlStream stream, StringReader reader, List<Diagnostic> diagnostics)
    {
        try
        {
            stream.Load(reader);
            return true;
        }
        catch (YamlException ex)
        {
            var line = ex.Start.Line > 0 ? (int)ex.Start.Line : 1;
            var col = ex.Start.Column > 0 ? (int)ex.Start.Column : 1;
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InvalidSyntax,
                DiagnosticSeverity.Error,
                ex.Message,
                new DiagnosticLocation(line, col)));
            return false;
        }
    }

    private static StructuredValue ConvertNode(
        YamlNode node,
        ConversionOptions options,
        ref int visitedNodes,
        List<Diagnostic> diagnostics)
    {
        visitedNodes++;
        if (visitedNodes > options.MaxNodes)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.NodeLimitExceeded,
                DiagnosticSeverity.Error,
                $"YAML node expansion exceeded MaxNodes ({options.MaxNodes})."));
            return StructuredValue.Null;
        }

        return node switch
        {
            YamlScalarNode scalar => ParseScalar(scalar),
            YamlSequenceNode seq => ConvertSequence(seq, options, ref visitedNodes, diagnostics),
            YamlMappingNode map => ConvertMapping(map, options, ref visitedNodes, diagnostics),
            _ => StructuredValue.Null
        };
    }

    private static StructuredValue ConvertSequence(
        YamlSequenceNode seq,
        ConversionOptions options,
        ref int visitedNodes,
        List<Diagnostic> diagnostics)
    {
        var items = new List<StructuredValue>(seq.Children.Count);
        for (var i = 0; i < seq.Children.Count && !HasFatalError(diagnostics); i++)
        {
            items.Add(ConvertNode(seq.Children[i], options, ref visitedNodes, diagnostics));
        }

        return StructuredValue.FromArray(items);
    }

    private static StructuredValue ConvertMapping(
        YamlMappingNode map,
        ConversionOptions options,
        ref int visitedNodes,
        List<Diagnostic> diagnostics)
    {
        var entries = new List<KeyValuePair<string, StructuredValue>>(map.Children.Count);
        foreach (var pair in map.Children.TakeWhile(_ => !HasFatalError(diagnostics)))
        {
            var key = pair.Key is YamlScalarNode ks ? ks.Value ?? string.Empty : pair.Key.ToString();
            var val = ConvertNode(pair.Value, options, ref visitedNodes, diagnostics);
            entries.Add(new KeyValuePair<string, StructuredValue>(key, val));
        }

        return StructuredValue.FromObject(entries);
    }

    private static StructuredValue ParseScalar(YamlScalarNode scalar)
    {
        var raw = scalar.Value;
        if (raw is null)
        {
            return StructuredValue.Null;
        }

        return scalar.Style == ScalarStyle.Plain
            ? ParsePlainScalar(raw)
            : StructuredValue.FromString(raw);
    }

    private static StructuredValue ParsePlainScalar(string raw)
    {
        if (string.Equals(raw, "null", StringComparison.OrdinalIgnoreCase) || string.Equals(raw, "~", StringComparison.Ordinal))
        {
            return StructuredValue.Null;
        }

        if (string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase))
        {
            return StructuredValue.FromBoolean(true);
        }

        if (string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase))
        {
            return StructuredValue.FromBoolean(false);
        }

        return decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
            ? StructuredValue.FromNumber(raw)
            : StructuredValue.FromString(raw);
    }

    private static void BuildBlocks(StructuredValue value, List<BlockNode> blocks)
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
            blocks.Add(new ParagraphNode([new TextRunNode(value.ObjectEntries[i].Key)]));
            BuildBlocks(value.ObjectEntries[i].Value, blocks);
        }
    }

    private static void AppendArrayBlocks(StructuredValue value, List<BlockNode> blocks)
    {
        for (var i = 0; i < value.ArrayItems.Count; i++)
        {
            BuildBlocks(value.ArrayItems[i], blocks);
        }
    }

    private static void AppendScalarBlock(StructuredValue value, List<BlockNode> blocks)
    {
        if (!string.IsNullOrEmpty(value.RawScalar))
        {
            blocks.Add(new ParagraphNode([new TextRunNode(value.RawScalar)]));
        }
    }

    private static bool HasFatalError(List<Diagnostic> diagnostics) =>
        diagnostics.Any(static d => d.Severity == DiagnosticSeverity.Error);
}
