using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Packages;

namespace MarkupToPlain.Formats.OpenDocument.Spreadsheet;

/// <summary>Reads OpenDocument Spreadsheet (.ods, .ots) packages safely without executing formulas or macros.</summary>
public sealed class OpenDocumentSpreadsheetReader : IFormatReader
{
    private const int MaxRepeatedExpansion = 256;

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
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var (package, diagnostics) = await SafePackageReader
            .OpenAsync(input.Stream, options.MaxInputBytes, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var diagList = new List<Diagnostic>(diagnostics);

        if (package is null)
        {
            return new FormatReadResult(null, diagList);
        }

        using var ownedPackage = package;
        var contentDoc = await ownedPackage
            .ReadEntryXmlAsync("content.xml", options, diagList, cancellationToken)
            .ConfigureAwait(false);
        if (contentDoc?.Root is null)
        {
            EnsureMissingContentDiagnostic(diagList);
            return new FormatReadResult(null, diagList);
        }

        var metadata = await OpenDocumentMetadataHelper
            .ReadMetadataAsync(ownedPackage, OdsDescriptor.Id, options, diagList, cancellationToken)
            .ConfigureAwait(false);

        var spreadsheet = contentDoc.Root
            .Element(OpenDocumentMetadataHelper.OfficeNs + "body")?
            .Element(OpenDocumentMetadataHelper.OfficeNs + "spreadsheet");

        var sheetFilter = options.FormatOptions.GetValueOrDefault("sheet");
        var blocks = new List<BlockNode>();
        var sheetObjects = new List<KeyValuePair<string, StructuredValue>>();
        var formulaCount = ExtractSheets(spreadsheet, sheetFilter, blocks, sheetObjects);

        var losses = new List<LossItem>();
        if (formulaCount > 0)
        {
            losses.Add(new LossItem("Formulas", "Spreadsheet formulas are preserved as non-evaluated attributes/values.", formulaCount));
        }

        var structured = StructuredValue.FromObject(sheetObjects);
        return new FormatReadResult(new Document(blocks, metadata, structuredData: structured), diagList, losses);
    }

    private static void EnsureMissingContentDiagnostic(List<Diagnostic> diagnostics)
    {
        if (!diagnostics.Any(static d => d.Severity == DiagnosticSeverity.Error))
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, "ODS package is missing 'content.xml'."));
        }
    }

    private static int ExtractSheets(
        XElement? spreadsheet,
        string? sheetFilter,
        List<BlockNode> blocks,
        List<KeyValuePair<string, StructuredValue>> sheetObjects)
    {
        if (spreadsheet is null)
        {
            return 0;
        }

        var formulaCount = 0;
        foreach (var sheetEl in spreadsheet.Elements(OpenDocumentMetadataHelper.TableNs + "table"))
        {
            formulaCount += TryProcessSheet(sheetEl, sheetFilter, blocks, sheetObjects);
        }

        return formulaCount;
    }

    private static int TryProcessSheet(
        XElement sheetEl,
        string? sheetFilter,
        List<BlockNode> blocks,
        List<KeyValuePair<string, StructuredValue>> sheetObjects)
    {
        var sheetName = sheetEl.Attribute(OpenDocumentMetadataHelper.TableNs + "name")?.Value ?? "Sheet";
        if (!string.IsNullOrWhiteSpace(sheetFilter) &&
            !string.Equals(sheetName, sheetFilter, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var (tableNode, structuredRows, formulasInSheet) = ParseSheet(sheetEl, sheetName);
        blocks.Add(new SectionNode([tableNode], sheetName));
        sheetObjects.Add(new KeyValuePair<string, StructuredValue>(sheetName, StructuredValue.FromArray(structuredRows)));
        return formulasInSheet;
    }

    private static (TableNode Table, List<StructuredValue> StructuredRows, int Formulas) ParseSheet(
        XElement sheetEl,
        string sheetName)
    {
        var tableRows = new List<TableRowNode>();
        var structuredRows = new List<StructuredValue>();
        var formulaCount = 0;

        foreach (var rowEl in sheetEl.Elements(OpenDocumentMetadataHelper.TableNs + "table-row"))
        {
            formulaCount += ParseSheetRow(rowEl, tableRows, structuredRows);
        }

        return (new TableNode(tableRows, sheetName), structuredRows, formulaCount);
    }

    private static int ParseSheetRow(
        XElement rowEl,
        List<TableRowNode> tableRows,
        List<StructuredValue> structuredRows)
    {
        var cells = new List<TableCellNode>();
        var structuredCells = new List<StructuredValue>();
        var formulaCount = 0;

        foreach (var cellEl in rowEl.Elements())
        {
            formulaCount += ProcessRowCell(cellEl, cells, structuredCells);
        }

        if (cells.Count > 0 && cells.Any(static c => c.Blocks.Count > 0))
        {
            tableRows.Add(new TableRowNode(cells));
            structuredRows.Add(StructuredValue.FromArray(structuredCells));
        }

        return formulaCount;
    }

    private static int ProcessRowCell(
        XElement cellEl,
        List<TableCellNode> cells,
        List<StructuredValue> structuredCells)
    {
        if (cellEl.Name != OpenDocumentMetadataHelper.TableNs + "table-cell" &&
            cellEl.Name != OpenDocumentMetadataHelper.TableNs + "covered-table-cell")
        {
            return 0;
        }

        var repeatCount = ParseRepeatCount(cellEl);
        var cellText = ExtractCellDisplayText(cellEl);
        var formula = cellEl.Attribute(OpenDocumentMetadataHelper.TableNs + "formula")?.Value;
        var formulasInCell = string.IsNullOrWhiteSpace(formula) ? 0 : 1;

        if (IsTrailingEmptyRepeat(cellEl, repeatCount, cellText, formula))
        {
            return formulasInCell;
        }

        var attrs = string.IsNullOrWhiteSpace(formula)
            ? null
            : new[] { new DocumentProperty("formula", formula) };
        var structuredVal = ConvertCellToStructuredValue(cellEl, cellText);
        ExpandRepeatedCell(repeatCount, cellText, attrs, structuredVal, cells, structuredCells);
        return formulasInCell;
    }

    private static int ParseRepeatCount(XElement cellEl)
    {
        var rawRepeat = cellEl.Attribute(OpenDocumentMetadataHelper.TableNs + "number-columns-repeated")?.Value;
        return int.TryParse(rawRepeat, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedRepeat) && parsedRepeat > 0
            ? Math.Min(parsedRepeat, MaxRepeatedExpansion)
            : 1;
    }

    private static bool IsTrailingEmptyRepeat(XElement cellEl, int repeatCount, string cellText, string? formula) =>
        repeatCount > 1 && string.IsNullOrEmpty(cellText) && string.IsNullOrEmpty(formula) && !cellEl.ElementsAfterSelf().Any();

    private static void ExpandRepeatedCell(
        int repeatCount,
        string cellText,
        DocumentProperty[]? attrs,
        StructuredValue structuredVal,
        List<TableCellNode> cells,
        List<StructuredValue> structuredCells)
    {
        for (var r = 0; r < repeatCount; r++)
        {
            var cellBlocks = string.IsNullOrEmpty(cellText)
                ? Array.Empty<BlockNode>()
                : new BlockNode[] { new ParagraphNode([new TextRunNode(cellText)], attributes: attrs) };
            cells.Add(new TableCellNode(cellBlocks));
            structuredCells.Add(structuredVal);
        }
    }

    private static string ExtractCellDisplayText(XElement cellEl)
    {
        var paragraphs = cellEl.Elements(OpenDocumentMetadataHelper.TextNs + "p")
            .Select(static p => p.Value.Trim())
            .Where(static s => s.Length > 0)
            .ToArray();

        if (paragraphs.Length > 0)
        {
            return string.Join(' ', paragraphs);
        }

        return cellEl.Attribute(OpenDocumentMetadataHelper.OfficeNs + "value")?.Value ?? string.Empty;
    }

    private static StructuredValue ConvertCellToStructuredValue(XElement cellEl, string display)
    {
        var valueType = cellEl.Attribute(OpenDocumentMetadataHelper.OfficeNs + "value-type")?.Value;
        var rawValue = cellEl.Attribute(OpenDocumentMetadataHelper.OfficeNs + "value")?.Value;

        return valueType switch
        {
            "float" or "currency" or "percentage" when !string.IsNullOrWhiteSpace(rawValue) => StructuredValue.FromNumber(rawValue),
            "boolean" when bool.TryParse(cellEl.Attribute(OpenDocumentMetadataHelper.OfficeNs + "boolean-value")?.Value, out var b) => StructuredValue.FromBoolean(b),
            _ => StructuredValue.FromString(display)
        };
    }
}
