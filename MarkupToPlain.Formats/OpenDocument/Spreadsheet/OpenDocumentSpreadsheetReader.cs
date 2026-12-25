using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.OpenDocument.Spreadsheet;

/// <summary>Reads OpenDocument Spreadsheet (.ods, .ots) packages safely without executing formulas or macros.</summary>
public sealed class OpenDocumentSpreadsheetReader : IFormatReader
{
    private const int LastColumn = 16384;
    private const int MaxRepeatedRows = 1000;

    /// <summary>Gets the canonical descriptor for OpenDocument Spreadsheet.</summary>
    public static FormatDescriptor OdsDescriptor { get; } = new(
        new FormatIdentifier("ods"),
        "OpenDocument Spreadsheet (ODS / OTS)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".ods", ".ots"],
        ["application/vnd.oasis.opendocument.spreadsheet", "application/vnd.oasis.opendocument.spreadsheet-template"],
        "ODF 1.4 Spreadsheet subset",
        "Extracts ordered worksheets, cell text/values, merged spans, and formulas as text expressions without evaluating formulas or macros.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OdsDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        var (package, diagnostics) = await OpenDocumentPackage.LoadAsync(input, OdsDescriptor.Id, "spreadsheet", options, cancellationToken).ConfigureAwait(false);
        if (package is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        var blocks = new List<BlockNode>();
        var sheets = new List<KeyValuePair<string, StructuredValue>>();
        var formulas = 0;
        foreach (var sheet in SelectSheets(package, options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = sheet.Attribute(OpenDocumentMetadataHelper.TableNs + "name")?.Value ?? "Sheet";
            var rows = new List<TableRowNode>();
            var values = new List<StructuredValue>();
            foreach (var row in OpenDocumentParser.Rows(sheet))
            {
                formulas += ReadRow(row, package.Parser, rows, values);
            }

            blocks.Add(new SectionNode([new TableNode(rows)], name));
            sheets.Add(new KeyValuePair<string, StructuredValue>(name, StructuredValue.FromArray(values)));
        }

        if (formulas > 0)
        {
            package.Losses.Add(new LossItem("Formulas", "Spreadsheet formulas are preserved as non-evaluated attributes/values.", formulas));
        }

        return new FormatReadResult(new Document(blocks, package.Metadata, structuredData: StructuredValue.FromObject(sheets)), diagnostics, package.Losses);
    }

    private static List<XElement> SelectSheets(OpenDocumentPackage package, ConversionOptions options)
    {
        var sheets = package.Body?.Elements(OpenDocumentMetadataHelper.TableNs + "table").ToList() ?? [];
        if (options.FormatOptions.GetValueOrDefault("sheet") is { Length: > 0 } wanted)
        {
            return sheets.Where(s => string.Equals(s.Attribute(OpenDocumentMetadataHelper.TableNs + "name")?.Value, wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (options.IncludeHiddenContent)
        {
            return sheets;
        }

        var visible = sheets.Where(s => !package.Parser.Styles.IsHiddenTable(OpenDocumentStyles.Value(s, "style-name"))).ToList();
        if (visible.Count < sheets.Count)
        {
            package.Losses.Add(new LossItem("HiddenSheets", "Hidden sheets omitted because IncludeHiddenContent is false.", sheets.Count - visible.Count));
        }

        return visible;
    }

    private static int ReadRow(XElement row, OpenDocumentParser parser, List<TableRowNode> rows, List<StructuredValue> values)
    {
        var cells = new List<TableCellNode>();
        var rowValues = new List<StructuredValue>();
        var filled = 0;
        var formulas = 0;
        foreach (var cell in row.Elements().Where(static e => e.Name.LocalName is "table-cell" or "covered-table-cell"))
        {
            var formula = cell.Attribute(OpenDocumentMetadataHelper.TableNs + "formula")?.Value;
            formulas += string.IsNullOrWhiteSpace(formula) ? 0 : 1;
            var inlines = ReadCell(cell, parser);
            var node = new TableCellNode(inlines.Count == 0
                ? []
                : [new ParagraphNode(inlines, attributes: string.IsNullOrWhiteSpace(formula) ? null : [new DocumentProperty("formula", formula)])]);
            var value = inlines.Count == 0 ? StructuredValue.Null : ConvertValue(cell, string.Concat(inlines.Select(PlainText)));
            var count = Math.Min(Repeated(cell, "number-columns-repeated"), Math.Max(0, LastColumn - cells.Count));
            cells.AddRange(Enumerable.Repeat(node, count));
            rowValues.AddRange(Enumerable.Repeat(value, count));
            filled = inlines.Count > 0 ? cells.Count : filled;
        }

        if (filled > 0)
        {
            var copies = Math.Min(Repeated(row, "number-rows-repeated"), MaxRepeatedRows);
            rows.AddRange(Enumerable.Repeat(new TableRowNode(cells.GetRange(0, filled)), copies));
            values.AddRange(Enumerable.Repeat(StructuredValue.FromArray(rowValues.GetRange(0, filled)), copies));
        }

        return formulas;
    }

    private static int Repeated(XElement element, string name) =>
        int.TryParse(element.Attribute(OpenDocumentMetadataHelper.TableNs + name)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? Math.Max(1, count) : 1;

    private static List<InlineNode> ReadCell(XElement cell, OpenDocumentParser parser)
    {
        // Dates are shown in the format of each computer; the value itself is always year, month, and day.
        if (cell.Attribute(OpenDocumentMetadataHelper.OfficeNs + "date-value")?.Value is { Length: > 0 } date)
        {
            return [new TextRunNode(date.Replace("T00:00:00", string.Empty, StringComparison.Ordinal).Replace('T', ' '))];
        }

        var output = new List<InlineNode>();
        foreach (var paragraph in cell.Elements(OpenDocumentMetadataHelper.TextNs + "p"))
        {
            var inlines = parser.ReadInlines(paragraph, plain: false, out _);
            if (inlines.Count > 0 && output.Count > 0)
            {
                output.Add(new TextRunNode(" "));
            }

            output.AddRange(inlines);
        }

        if (output.Count == 0 && cell.Attribute(OpenDocumentMetadataHelper.OfficeNs + "value")?.Value is { Length: > 0 } value)
        {
            output.Add(new TextRunNode(value));
        }

        return output;
    }

    private static string PlainText(InlineNode inline) =>
        inline is TextRunNode text ? text.Text : string.Concat(inline.EnumerateChildren().OfType<InlineNode>().Select(PlainText));

    private static StructuredValue ConvertValue(XElement cell, string display)
    {
        var raw = cell.Attribute(OpenDocumentMetadataHelper.OfficeNs + "value")?.Value;
        return cell.Attribute(OpenDocumentMetadataHelper.OfficeNs + "value-type")?.Value switch
        {
            "float" or "currency" or "percentage" when !string.IsNullOrWhiteSpace(raw) => StructuredValue.FromNumber(raw),
            "boolean" when bool.TryParse(cell.Attribute(OpenDocumentMetadataHelper.OfficeNs + "boolean-value")?.Value, out var flag) => StructuredValue.FromBoolean(flag),
            _ => StructuredValue.FromString(display)
        };
    }
}