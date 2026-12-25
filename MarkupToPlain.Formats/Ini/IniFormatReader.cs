using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Ini;

/// <summary>Reads INI configuration files into <see cref="StructuredValue"/> and IR sections.</summary>
public sealed class IniFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for INI.</summary>
    public static FormatDescriptor IniDescriptor { get; } = new(
        new FormatIdentifier("ini"),
        "INI",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".ini", ".cfg", ".conf"],
        ["text/plain"],
        "INI configuration subset",
        "Supports [section] headers, key=value pairs, and #/; comments.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => IniDescriptor;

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
        var rootEntries = new Dictionary<string, List<KeyValuePair<string, StructuredValue>>>(StringComparer.OrdinalIgnoreCase);
        var topLevel = new List<KeyValuePair<string, StructuredValue>>();
        var sectionOrder = new List<string>();
        string? currentSection = null;

        using var reader = new StringReader(text);
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } rawLine)
        {
            currentSection = ProcessIniLine(rawLine.Trim(), currentSection, rootEntries, topLevel, sectionOrder);
        }

        for (var i = 0; i < sectionOrder.Count; i++)
        {
            var name = sectionOrder[i];
            topLevel.Add(new KeyValuePair<string, StructuredValue>(name, StructuredValue.FromObject(rootEntries[name])));
        }

        var structured = StructuredValue.FromObject(topLevel);
        var blocks = new List<BlockNode>(topLevel.Count);
        for (var i = 0; i < topLevel.Count; i++)
        {
            blocks.Add(BuildIniBlock(topLevel[i]));
        }

        return new FormatReadResult(
            new Document(blocks, new DocumentMetadata(sourceFormat: IniDescriptor.Id), structuredData: structured),
            Array.Empty<Diagnostic>());
    }

    private static string? ProcessIniLine(
        string line,
        string? currentSection,
        Dictionary<string, List<KeyValuePair<string, StructuredValue>>> rootEntries,
        List<KeyValuePair<string, StructuredValue>> topLevel,
        List<string> sectionOrder)
    {
        if (line.Length == 0 ||
            line.StartsWith(';', StringComparison.Ordinal) ||
            line.StartsWith('#', StringComparison.Ordinal))
        {
            return currentSection;
        }

        if (line.StartsWith('[', StringComparison.Ordinal) &&
            line.EndsWith(']', StringComparison.Ordinal) &&
            line.Length > 2)
        {
            var sectionName = line[1..^1].Trim();
            EnsureSectionRegistered(sectionName, rootEntries, sectionOrder);
            return sectionName;
        }

        var eq = line.IndexOf('=', StringComparison.Ordinal);
        if (eq <= 0)
        {
            return currentSection;
        }

        var entry = new KeyValuePair<string, StructuredValue>(
            line[..eq].Trim(),
            StructuredValue.FromString(line[(eq + 1)..].Trim()));
        var targetList = currentSection is null ? topLevel : rootEntries[currentSection];
        targetList.Add(entry);
        return currentSection;
    }

    private static void EnsureSectionRegistered(
        string sectionName,
        Dictionary<string, List<KeyValuePair<string, StructuredValue>>> rootEntries,
        List<string> sectionOrder)
    {
        if (!rootEntries.ContainsKey(sectionName))
        {
            rootEntries[sectionName] = new List<KeyValuePair<string, StructuredValue>>();
            sectionOrder.Add(sectionName);
        }
    }

    private static BlockNode BuildIniBlock(KeyValuePair<string, StructuredValue> item)
    {
        if (item.Value.Kind != StructuredValueKind.Mapping)
        {
            return new ParagraphNode([new TextRunNode(string.Concat(item.Key, " = ", item.Value.RawScalar))]);
        }

        var sectionBlocks = new List<BlockNode>(item.Value.ObjectEntries.Count);
        for (var j = 0; j < item.Value.ObjectEntries.Count; j++)
        {
            var kv = item.Value.ObjectEntries[j];
            sectionBlocks.Add(new ParagraphNode([new TextRunNode(string.Concat(kv.Key, " = ", kv.Value.RawScalar))]));
        }

        return new SectionNode(sectionBlocks, item.Key);
    }
}
