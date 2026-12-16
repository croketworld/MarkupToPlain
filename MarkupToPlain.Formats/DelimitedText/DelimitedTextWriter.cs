using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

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

        var sb = new StringBuilder();
        WriteDocumentBody(sb, document, _delimiter);

        var resultText = sb.ToString().TrimEnd();
        var bytes = output.Encoding.GetBytes(resultText);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, resultText);
    }

    private static void WriteDocumentBody(StringBuilder sb, Document document, char delimiter)
    {
        var table = FindFirstTable(document.Blocks);
        if (table is not null)
        {
            WriteTable(sb, table, delimiter);
            return;
        }

        if (document.StructuredData is not null)
        {
            WriteStructured(sb, document.StructuredData, delimiter);
        }
    }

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

    private static void WriteTable(StringBuilder sb, TableNode table, char delimiter)
    {
        for (var r = 0; r < table.Rows.Count; r++)
        {
            WriteTableRow(sb, table.Rows[r], delimiter);
        }
    }

    private static void WriteTableRow(StringBuilder sb, TableRowNode row, char delimiter)
    {
        for (var c = 0; c < row.Cells.Count; c++)
        {
            AppendDelimiterIfNeeded(sb, c, delimiter);
            var cellText = ExtractBlocksText(row.Cells[c].Blocks);
            sb.Append(EscapeField(cellText, delimiter));
        }

        sb.AppendLine();
    }

    private static void WriteStructured(StringBuilder sb, StructuredValue value, char delimiter)
    {
        if (value.Kind != StructuredValueKind.Array || value.ArrayItems.Count == 0)
        {
            return;
        }

        var first = value.ArrayItems[0];
        if (first.Kind != StructuredValueKind.Mapping)
        {
            return;
        }

        var headers = WriteHeaderRow(sb, first, delimiter);
        for (var r = 0; r < value.ArrayItems.Count; r++)
        {
            WriteObjectRow(sb, value.ArrayItems[r], headers, delimiter);
        }
    }

    private static List<string> WriteHeaderRow(StringBuilder sb, StructuredValue firstObject, char delimiter)
    {
        var headers = new List<string>(firstObject.ObjectEntries.Count);
        for (var i = 0; i < firstObject.ObjectEntries.Count; i++)
        {
            var key = firstObject.ObjectEntries[i].Key;
            headers.Add(key);
            AppendDelimiterIfNeeded(sb, i, delimiter);
            sb.Append(EscapeField(key, delimiter));
        }

        sb.AppendLine();
        return headers;
    }

    private static void WriteObjectRow(StringBuilder sb, StructuredValue rowObj, List<string> headers, char delimiter)
    {
        for (var c = 0; c < headers.Count; c++)
        {
            AppendDelimiterIfNeeded(sb, c, delimiter);
            var raw = FindEntryValue(rowObj, headers[c]);
            sb.Append(EscapeField(raw, delimiter));
        }

        sb.AppendLine();
    }

    private static void AppendDelimiterIfNeeded(StringBuilder sb, int columnIndex, char delimiter)
    {
        if (columnIndex > 0)
        {
            sb.Append(delimiter);
        }
    }

    private static string FindEntryValue(StructuredValue obj, string key)
    {
        var i = 0;
        while (i < obj.ObjectEntries.Count && !string.Equals(obj.ObjectEntries[i].Key, key, StringComparison.Ordinal))
        {
            i++;
        }

        return i < obj.ObjectEntries.Count
            ? obj.ObjectEntries[i].Value.RawScalar ?? string.Empty
            : string.Empty;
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

    private static string ExtractBlocksText(IReadOnlyList<BlockNode> blocks)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < blocks.Count; i++)
        {
            AppendBlockText(sb, blocks[i], i > 0);
        }

        return sb.ToString();
    }

    private static void AppendBlockText(StringBuilder sb, BlockNode block, bool prependSpace)
    {
        if (prependSpace)
        {
            sb.Append(' ');
        }

        if (block is not ParagraphNode paragraph)
        {
            return;
        }

        for (var j = 0; j < paragraph.Inlines.Count; j++)
        {
            AppendInlineText(sb, paragraph.Inlines[j]);
        }
    }

    private static void AppendInlineText(StringBuilder sb, InlineNode inline)
    {
        if (inline is TextRunNode tr)
        {
            sb.Append(tr.Text);
        }
    }
}
