using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.DelimitedText;

/// <summary>Reads RFC 4180 compliant CSV and TSV documents into <see cref="TableNode"/> and <see cref="StructuredValue"/>.</summary>
public sealed class DelimitedTextReader : IFormatReader
{
    private const string TsvFormatId = "TSV";
    private const char DefaultCsvDelimiter = ',';
    private const char DefaultTsvDelimiter = '\t';

    private readonly FormatDescriptor _descriptor;
    private readonly DelimitedTextOptions _delimitedOptions;
    private readonly bool _detectsDelimiter;

    /// <summary>Gets the canonical descriptor for CSV.</summary>
    public static FormatDescriptor CsvDescriptor { get; } = new(
        new FormatIdentifier("csv"),
        "CSV",
        FormatStatus.Stable,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean | FormatCapabilities.Streaming,
        [".csv"],
        ["text/csv"],
        "RFC 4180",
        "Supports quoted fields, escaped quotes, CRLF/LF, and multiline records.");

    /// <summary>Gets the canonical descriptor for TSV.</summary>
    public static FormatDescriptor TsvDescriptor { get; } = new(
        new FormatIdentifier("tsv"),
        "TSV",
        FormatStatus.Stable,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean | FormatCapabilities.Streaming,
        [".tsv"],
        ["text/tab-separated-values"],
        "IANA TSV",
        "Tab-delimited text supporting quoted and multiline records.");

    /// <summary>Initializes a new <see cref="DelimitedTextReader"/>.</summary>
    public DelimitedTextReader(FormatDescriptor? descriptor = null, DelimitedTextOptions? delimitedOptions = null)
    {
        _descriptor = descriptor ?? CsvDescriptor;
        _detectsDelimiter = delimitedOptions is null && !string.Equals(_descriptor.Id.Value, TsvFormatId, StringComparison.Ordinal);
        _delimitedOptions = delimitedOptions ?? new DelimitedTextOptions
        {
            Delimiter = string.Equals(_descriptor.Id.Value, TsvFormatId, StringComparison.Ordinal) ? DefaultTsvDelimiter : DefaultCsvDelimiter
        };
    }

    /// <inheritdoc />
    public FormatDescriptor Descriptor => _descriptor;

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
        var delimiter = DelimitedTextOptions.Requested(options, DelimitedTextOptions.DelimiterOption)
            ?? (_detectsDelimiter ? DetectDelimiter(ref text) : _delimitedOptions.Delimiter);
        var rows = ParseRecords(text, delimiter, diagnostics);
        if (diagnostics.Count > 0)
        {
            return new FormatReadResult(null, diagnostics);
        }

        var tableRows = BuildTableRows(rows, _delimitedOptions.HasHeaderRecord);
        var structured = BuildStructuredRows(rows, _delimitedOptions.HasHeaderRecord);
        var blocks = tableRows.Count > 0 ? new BlockNode[] { new TableNode(tableRows) } : Array.Empty<BlockNode>();
        var doc = new Document(blocks, new DocumentMetadata(sourceFormat: _descriptor.Id), structuredData: structured);
        return new FormatReadResult(doc, diagnostics);
    }

    /// <summary>In many languages spreadsheets separate the columns with semicolons, because the comma is for decimals.</summary>
    private static char DetectDelimiter(ref string text)
    {
        if (text.StartsWith("sep=", StringComparison.OrdinalIgnoreCase) && text.Length > 5 && text[5] is ('\r' or '\n'))
        {
            var declared = text[4];
            text = text[5..].TrimStart('\r', '\n');
            return declared;
        }

        var counts = new Dictionary<char, int> { [DefaultCsvDelimiter] = 0, [';'] = 0, ['\t'] = 0, ['|'] = 0 };
        var inQuotes = false;
        foreach (var character in text)
        {
            inQuotes ^= character == '"';
            if (!inQuotes && character is ('\r' or '\n'))
            {
                break;
            }

            if (!inQuotes && counts.TryGetValue(character, out var count))
            {
                counts[character] = count + 1;
            }
        }

        return counts.MaxBy(static c => c.Value).Key;
    }

    private static List<TableRowNode> BuildTableRows(List<List<string>> rows, bool hasHeaderRecord)
    {
        var tableRows = new List<TableRowNode>(rows.Count);
        for (var r = 0; r < rows.Count; r++)
        {
            var isHeader = hasHeaderRecord && r == 0;
            tableRows.Add(BuildTableRow(rows[r], isHeader));
        }

        return tableRows;
    }

    private static TableRowNode BuildTableRow(List<string> row, bool isHeader)
    {
        var cells = new List<TableCellNode>(row.Count);
        for (var c = 0; c < row.Count; c++)
        {
            cells.Add(new TableCellNode([new ParagraphNode([new TextRunNode(row[c])])], isHeader));
        }

        return new TableRowNode(cells, isHeader);
    }

    internal static List<List<string>> ParseRecords(string text, char delimiter, List<Diagnostic> diagnostics)
    {
        var records = new List<List<string>>();
        if (text.Length == 0)
        {
            return records;
        }

        var currentRow = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var fieldStarted = false;
        var line = 1;

        for (var i = 0; i < text.Length; i++)
        {
            AdvanceCharacter(
                text,
                ref i,
                delimiter,
                records,
                ref currentRow,
                field,
                ref inQuotes,
                ref fieldStarted,
                ref line);
        }

        if (inQuotes)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InvalidSyntax,
                DiagnosticSeverity.Error,
                "Unterminated quoted field in delimited text.",
                new DiagnosticLocation(line)));
            return records;
        }

        if (field.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(field.ToString());
            records.Add(currentRow);
        }

        return records;
    }

    private static void AdvanceCharacter(
        string text,
        ref int index,
        char delimiter,
        List<List<string>> records,
        ref List<string> currentRow,
        StringBuilder field,
        ref bool inQuotes,
        ref bool fieldStarted,
        ref int line)
    {
        if (inQuotes)
        {
            AdvanceQuotedCharacter(text, ref index, field, ref inQuotes, ref line);
            return;
        }

        var ch = text[index];
        if (ch == '"' && !fieldStarted)
        {
            inQuotes = true;
            fieldStarted = true;
            return;
        }

        if (ch == delimiter)
        {
            currentRow.Add(field.ToString());
            field.Clear();
            fieldStarted = false;
            return;
        }

        if (ch == '\r')
        {
            AdvanceCarriageReturn(text, ref index, records, ref currentRow, field, ref fieldStarted, ref line);
            return;
        }

        if (ch == '\n')
        {
            line++;
            FlushRow(records, ref currentRow, field, ref fieldStarted);
            return;
        }

        field.Append(ch);
        fieldStarted = true;
    }

    private static void AdvanceQuotedCharacter(
        string text,
        ref int index,
        StringBuilder field,
        ref bool inQuotes,
        ref int line)
    {
        var ch = text[index];
        if (ch == '"')
        {
            HandleQuotedQuote(text, ref index, field, ref inQuotes);
            return;
        }

        if (ch == '\n')
        {
            line++;
        }

        field.Append(ch);
    }

    private static void HandleQuotedQuote(string text, ref int index, StringBuilder field, ref bool inQuotes)
    {
        if (index + 1 < text.Length && text[index + 1] == '"')
        {
            field.Append('"');
            index++;
            return;
        }

        inQuotes = false;
    }

    private static void AdvanceCarriageReturn(
        string text,
        ref int index,
        List<List<string>> records,
        ref List<string> currentRow,
        StringBuilder field,
        ref bool fieldStarted,
        ref int line)
    {
        if (index + 1 < text.Length && text[index + 1] == '\n')
        {
            index++;
        }

        line++;
        FlushRow(records, ref currentRow, field, ref fieldStarted);
    }

    private static void FlushRow(
        List<List<string>> records,
        ref List<string> currentRow,
        StringBuilder field,
        ref bool fieldStarted)
    {
        currentRow.Add(field.ToString());
        field.Clear();
        records.Add(currentRow);
        currentRow = new List<string>();
        fieldStarted = false;
    }

    private static StructuredValue BuildStructuredRows(List<List<string>> rows, bool hasHeader)
    {
        if (rows.Count == 0)
        {
            return StructuredValue.FromArray(Array.Empty<StructuredValue>());
        }

        if (!hasHeader || rows.Count == 1)
        {
            return BuildArrayStructuredRows(rows);
        }

        return BuildHeaderObjectRows(rows);
    }

    private static StructuredValue BuildArrayStructuredRows(List<List<string>> rows)
    {
        var list = new List<StructuredValue>(rows.Count);
        for (var r = 0; r < rows.Count; r++)
        {
            list.Add(BuildArrayRow(rows[r]));
        }

        return StructuredValue.FromArray(list);
    }

    private static StructuredValue BuildArrayRow(List<string> row)
    {
        var rowItems = new List<StructuredValue>(row.Count);
        for (var c = 0; c < row.Count; c++)
        {
            rowItems.Add(StructuredValue.FromString(row[c]));
        }

        return StructuredValue.FromArray(rowItems);
    }

    private static StructuredValue BuildHeaderObjectRows(List<List<string>> rows)
    {
        var headers = rows[0];
        var objects = new List<StructuredValue>(rows.Count - 1);
        for (var r = 1; r < rows.Count; r++)
        {
            objects.Add(BuildObjectRow(headers, rows[r]));
        }

        return StructuredValue.FromArray(objects);
    }

    private static StructuredValue BuildObjectRow(List<string> headers, List<string> row)
    {
        var entries = new List<KeyValuePair<string, StructuredValue>>();
        var count = Math.Max(headers.Count, row.Count);
        for (var c = 0; c < count; c++)
        {
            var key = c < headers.Count && !string.IsNullOrEmpty(headers[c])
                ? headers[c]
                : string.Concat("column_", (c + 1).ToString(CultureInfo.InvariantCulture));
            var val = c < row.Count ? row[c] : string.Empty;
            entries.Add(new KeyValuePair<string, StructuredValue>(key, StructuredValue.FromString(val)));
        }

        return StructuredValue.FromObject(entries);
    }
}
