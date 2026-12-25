using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Ini;

/// <summary>Serializes structured documents to INI configuration text.</summary>
public sealed class IniFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => IniFormatReader.IniDescriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        var losses = StructuredData.EstimateTextLoss(document).ToList();
        var lines = GetSections(document).SelectMany(static s => s.Entries).Count(static e => e.Value.RawScalar?.Contains('\n', StringComparison.Ordinal) == true);
        if (lines > 0)
        {
            losses.Add(new LossItem("MultilineValues", "INI files keep each value in a line, so line breaks are written as \\n.", lines));
        }

        return new LossReport(losses);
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

        var sb = new StringBuilder();
        foreach (var (section, entries) in GetSections(document))
        {
            if (section.Length > 0)
            {
                sb.Append(sb.Length > 0 ? "\n" : string.Empty).Append('[').Append(section).Append("]\n");
            }

            foreach (var entry in entries)
            {
                sb.Append(entry.Key).Append(" = ").Append((entry.Value.RawScalar ?? string.Empty).ReplaceLineEndings("\\n")).Append('\n');
            }
        }

        var text = sb.ToString().TrimEnd('\n');        var bytes = output.Encoding.GetBytes(text);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, text);
    }

    /// <summary>The values without a section go first, because a section only ends where another begins.</summary>
    private static IEnumerable<(string Name, IEnumerable<KeyValuePair<string, StructuredValue>> Entries)> GetSections(Document document)
    {
        var data = StructuredData.Get(document);
        if (data.Kind != StructuredValueKind.Mapping)
        {
            return [(string.Empty, StructuredData.Flatten(string.Empty, data))];
        }

        var loose = data.ObjectEntries.Where(static e => !IsSection(e.Value)).SelectMany(static e => StructuredData.Flatten(e.Key, e.Value));
        return data.ObjectEntries.Where(static e => IsSection(e.Value))
            .Select(static e => (e.Key, e.Value.ObjectEntries.SelectMany(static c => StructuredData.Flatten(c.Key, c.Value))))
            .Prepend((string.Empty, loose));
    }

    private static bool IsSection(StructuredValue value) => value.Kind == StructuredValueKind.Mapping && value.ObjectEntries.Count > 0;}
