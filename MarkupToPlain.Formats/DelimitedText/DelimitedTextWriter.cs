using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Text;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.DelimitedText;

/// <summary>Serializes tabular <see cref="Document"/> models or structured arrays to CSV or TSV.</summary>
public sealed class DelimitedTextWriter : IFormatWriter
{
    private const string TsvFormatId = "TSV";
    private const char DefaultCsvDelimiter = ',';
    private const char DefaultTsvDelimiter = '\t';

    private readonly FormatDescriptor _descriptor;
    private readonly char _delimiter;

    /// <summary>Initializes a new <see cref="DelimitedTextWriter"/>.</summary>
    public DelimitedTextWriter(FormatDescriptor? descriptor = null, char? delimiter = null)
    {
        _descriptor = descriptor ?? DelimitedTextReader.CsvDescriptor;
        _delimiter = delimiter ?? (string.Equals(_descriptor.Id.Value, TsvFormatId, StringComparison.Ordinal) ? DefaultTsvDelimiter : DefaultCsvDelimiter);
    }

    /// <inheritdoc />
    public FormatDescriptor Descriptor => _descriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        var tables = CountTables(document.Blocks);
        return (document.StructuredData is null || IsWorkbook(document)) && (tables > 1 || (tables == 1 && document.Blocks.Any(static b => b is not (TableNode or SectionNode))))
            ? new LossReport([new LossItem("OutsideFirstTable", "This format only keeps the first table of the document.", Math.Max(1, tables - 1))])
            : LossReport.Empty;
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

        var delimiter = DelimitedTextOptions.Requested(options, DelimitedTextOptions.OutputDelimiterOption)
            ?? DelimitedTextOptions.Requested(options, DelimitedTextOptions.DelimiterOption)
            ?? _delimiter;
        var sb = new StringBuilder();
        foreach (var row in GetRows(document, options))
        {
            sb.Append(string.Join(delimiter, row.Select(cell => EscapeField(cell, delimiter)))).Append('\n');
        }

        var resultText = sb.ToString().TrimEnd('\n');
        var bytes = output.Encoding.GetBytes(resultText);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, resultText);
    }

    private static IEnumerable<IReadOnlyList<string>> GetRows(Document document, ConversionOptions options)
    {
        var data = document.StructuredData;
        if (data is null || document.Blocks is [TableNode] || IsWorkbook(document))
        {
            var plain = PlainTextWriterOptions.FromConversionOptions(options);
            if (FindFirstTable(document.Blocks) is { } table)
            {
                return DocumentContent.ToGrid(table).Select(row => row.Select(cell =>
                    cell is null ? string.Empty : PlainTextWriter.Render(new Document(cell.Blocks), plain).Trim()).ToArray());
            }

            return PlainTextWriter.Render(document, plain).ReplaceLineEndings("\n").Split('\n').Where(static line => line.Length > 0).Select(static line => (string[])[line]);
        }

        if (data.Kind == StructuredValueKind.Array)
        {
            return data.ArrayItems.Any(static i => i.Kind == StructuredValueKind.Mapping) ? GetRecords(data.ArrayItems)
                : data.ArrayItems.Select(static item => item.Kind == StructuredValueKind.Array ? item.ArrayItems.Select(Text).ToArray() : [Text(item)]);
        }

        // Data that is not a list has a row for each value, with its name.
        return StructuredData.Flatten(string.Empty, data).Select(static e => (string[])[e.Key, Text(e.Value)]).Prepend(["name", "value"]);
    }

    /// <summary>The columns are all the names that any record uses, in order of appearance.</summary>
    private static List<string[]> GetRecords(IReadOnlyList<StructuredValue> items)
    {
        var records = items.Select(static item => StructuredData.Flatten(string.Empty, item).DistinctBy(static e => e.Key).ToDictionary(static e => e.Key, static e => Text(e.Value), StringComparer.Ordinal)).ToArray();
        var columns = items.SelectMany(static item => StructuredData.Flatten(string.Empty, item)).Select(static e => e.Key).Distinct(StringComparer.Ordinal).ToArray();
        return [columns, .. records.Select(record => columns.Select(c => record.GetValueOrDefault(c, string.Empty)).ToArray())];
    }

    private static string Text(StructuredValue value) =>
        value.Kind is StructuredValueKind.Mapping or StructuredValueKind.Array
            ? string.Join("; ", StructuredData.Flatten(string.Empty, value).Select(static e => e.Value.RawScalar))
            : value.RawScalar ?? string.Empty;

    /// <summary>A workbook has a section for each sheet, with its table inside.</summary>
    private static bool IsWorkbook(Document document) =>
        document.Blocks.Count > 0 && document.Blocks.All(static b => b is SectionNode { Children: [TableNode] });

    private static int CountTables(IReadOnlyList<BlockNode> blocks) =>
        blocks.Sum(static b => b is TableNode ? 1 : b is SectionNode section ? CountTables(section.Children) : 0);
    private static TableNode? FindFirstTable(IReadOnlyList<BlockNode> blocks)
    {
        var i = 0;
        TableNode? found = null;
        while (i < blocks.Count && found is null)
        {
            found = FindTableInBlock(blocks[i]);
            i++;
        }

        return found;
    }

    private static TableNode? FindTableInBlock(BlockNode block)
    {
        if (block is TableNode table)
        {
            return table;
        }

        if (block is SectionNode section)
        {
            return FindFirstTable(section.Children);
        }

        return null;
    }

    private static string EscapeField(string field, char delimiter)
    {
        var needsQuotes = field.Contains(delimiter, StringComparison.Ordinal) ||
                          field.Contains('"', StringComparison.Ordinal) ||
                          field.Contains('\n', StringComparison.Ordinal) ||
                          field.Contains('\r', StringComparison.Ordinal);

        if (!needsQuotes)
        {
            return field;
        }

        return string.Concat("\"", field.Replace("\"", "\"\"", StringComparison.Ordinal), "\"");
    }

}
