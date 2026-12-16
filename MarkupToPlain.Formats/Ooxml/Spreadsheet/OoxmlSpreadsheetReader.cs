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
using MarkupToPlain.Formats.Ooxml.Word;
using MarkupToPlain.Formats.Packages;

namespace MarkupToPlain.Formats.Ooxml.Spreadsheet;

/// <summary>Reads OOXML SpreadsheetML (.xlsx) workbooks safely without evaluating formulas or macros.</summary>
public sealed class OoxmlSpreadsheetReader : IFormatReader
{
    private static readonly XNamespace SmlNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>Gets the canonical descriptor for OOXML SpreadsheetML (.xlsx).</summary>
    public static FormatDescriptor XlsxDescriptor { get; } = new(
        new FormatIdentifier("xlsx"),
        "Office Open XML Excel (XLSX)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".xlsx"],
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"],
        "ECMA-376 SpreadsheetML subset",
        "Extracts ordered worksheets, shared strings, typed values, and formulas as expression attributes without executing formulas or VBA macros.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => XlsxDescriptor;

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
        var losses = new List<LossItem>();
        CheckVbaMacroLoss(ownedPackage, diagList, losses);

        var workbookDoc = await ownedPackage
            .ReadEntryXmlAsync("xl/workbook.xml", options, diagList, cancellationToken)
            .ConfigureAwait(false);
        if (workbookDoc?.Root is null)
        {
            AddMissingWorkbookDiagnosticIfNeeded(diagList);
            return new FormatReadResult(null, diagList, losses);
        }

        var rels = await OoxmlWordReader
            .ReadRelationshipsAsync(ownedPackage, "xl/_rels/workbook.xml.rels", options, diagList, cancellationToken)
            .ConfigureAwait(false);
        var sharedStrings = await ReadSharedStringsAsync(ownedPackage, options, diagList, cancellationToken)
            .ConfigureAwait(false);
        var metadata = await OoxmlWordReader
            .ReadCoreMetadataAsync(ownedPackage, XlsxDescriptor.Id, options, diagList, cancellationToken)
            .ConfigureAwait(false);

        var blocks = new List<BlockNode>();
        var sheetStructs = new List<KeyValuePair<string, StructuredValue>>();
        var formulaCount = await ReadAllWorksheetsAsync(
            ownedPackage,
            workbookDoc.Root,
            rels,
            sharedStrings,
            options,
            diagList,
            blocks,
            sheetStructs,
            cancellationToken).ConfigureAwait(false);

        if (formulaCount > 0)
        {
            losses.Add(new LossItem("Formulas", "Spreadsheet formulas are preserved as expressions and never recalculated.", formulaCount));
        }

        var structured = StructuredValue.FromObject(sheetStructs);
        return new FormatReadResult(new Document(blocks, metadata, structuredData: structured), diagList, losses);
    }

    private static void CheckVbaMacroLoss(SafePackageReader package, List<Diagnostic> diagnostics, List<LossItem> losses)
    {
        if (!package.Entries.Any(static e => e.NormalizedPath.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        diagnostics.Add(new Diagnostic(
            DiagnosticCodes.ActiveContentIgnored,
            DiagnosticSeverity.Info,
            "Ignored embedded VBA macro project (vbaProject.bin); macros are never executed."));
        losses.Add(new LossItem("Macros", "Embedded VBA macro binary is stripped.", 1));
    }

    private static void AddMissingWorkbookDiagnosticIfNeeded(List<Diagnostic> diagnostics)
    {
        if (diagnostics.Any(static d => d.Severity == DiagnosticSeverity.Error))
        {
            return;
        }

        diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, "XLSX package is missing 'xl/workbook.xml'."));
    }

    private static async Task<int> ReadAllWorksheetsAsync(
        SafePackageReader package,
        XElement workbookRoot,
        IReadOnlyDictionary<string, string> rels,
        IReadOnlyList<string> sharedStrings,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        List<BlockNode> blocks,
        List<KeyValuePair<string, StructuredValue>> sheetStructs,
        CancellationToken cancellationToken)
    {
        var sheetsEl = workbookRoot.Element(SmlNs + "sheets");
        if (sheetsEl is null)
        {
            return 0;
        }

        var sheetFilter = options.FormatOptions.GetValueOrDefault("sheet");
        var formulaCount = 0;

        foreach (var sheetRef in sheetsEl.Elements(SmlNs + "sheet"))
        {
            formulaCount += await ReadSingleWorksheetAsync(
                package,
                sheetRef,
                sheetFilter,
                rels,
                sharedStrings,
                options,
                diagnostics,
                blocks,
                sheetStructs,
                cancellationToken).ConfigureAwait(false);
        }

        return formulaCount;
    }

    private static async Task<int> ReadSingleWorksheetAsync(
        SafePackageReader package,
        XElement sheetRef,
        string? sheetFilter,
        IReadOnlyDictionary<string, string> rels,
        IReadOnlyList<string> sharedStrings,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        List<BlockNode> blocks,
        List<KeyValuePair<string, StructuredValue>> sheetStructs,
        CancellationToken cancellationToken)
    {
        var name = sheetRef.Attribute("name")?.Value ?? "Sheet";
        if (!string.IsNullOrWhiteSpace(sheetFilter) &&
            !string.Equals(name, sheetFilter, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var relId = sheetRef.Attribute(OoxmlWordReader.RNs + "id")?.Value;
        if (string.IsNullOrWhiteSpace(relId) || !rels.TryGetValue(relId, out var target))
        {
            return 0;
        }

        var sheetPath = target.StartsWith("xl/", StringComparison.OrdinalIgnoreCase)
            ? target.TrimStart('/')
            : string.Concat("xl/", target.TrimStart('/'));

        var sheetDoc = await package.ReadEntryXmlAsync(sheetPath, options, diagnostics, cancellationToken).ConfigureAwait(false);
        if (sheetDoc?.Root is null)
        {
            return 0;
        }

        var (tableNode, rowsStruct, sheetFormulas) = ParseWorksheet(sheetDoc.Root, name, sharedStrings);
        blocks.Add(new SectionNode([tableNode], name));
        sheetStructs.Add(new KeyValuePair<string, StructuredValue>(name, StructuredValue.FromArray(rowsStruct)));
        return sheetFormulas;
    }

    private static async Task<string[]> ReadSharedStringsAsync(
        SafePackageReader package,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (!package.ContainsEntry("xl/sharedStrings.xml"))
        {
            return Array.Empty<string>();
        }

        var sstDoc = await package.ReadEntryXmlAsync("xl/sharedStrings.xml", options, diagnostics, cancellationToken).ConfigureAwait(false);
        if (sstDoc?.Root is null)
        {
            return Array.Empty<string>();
        }

        var list = new List<string>();
        foreach (var si in sstDoc.Root.Elements(SmlNs + "si"))
        {
            var text = string.Concat(si.Descendants(SmlNs + "t").Select(static t => t.Value));
            list.Add(text);
        }

        return list.ToArray();
    }

    private static (TableNode Table, List<StructuredValue> StructuredRows, int Formulas) ParseWorksheet(
        XElement root,
        string sheetName,
        IReadOnlyList<string> sharedStrings)
    {
        var tableRows = new List<TableRowNode>();
        var structuredRows = new List<StructuredValue>();
        var formulaCount = 0;

        var sheetData = root.Element(SmlNs + "sheetData");
        if (sheetData is null)
        {
            return (new TableNode(tableRows, sheetName), structuredRows, formulaCount);
        }

        foreach (var rowEl in sheetData.Elements(SmlNs + "row"))
        {
            formulaCount += ParseWorksheetRow(rowEl, sharedStrings, tableRows, structuredRows);
        }

        return (new TableNode(tableRows, sheetName), structuredRows, formulaCount);
    }

    private static int ParseWorksheetRow(
        XElement rowEl,
        IReadOnlyList<string> sharedStrings,
        List<TableRowNode> tableRows,
        List<StructuredValue> structuredRows)
    {
        var cells = new List<TableCellNode>();
        var rowValues = new List<StructuredValue>();
        var formulaCount = 0;

        foreach (var cellEl in rowEl.Elements(SmlNs + "c"))
        {
            formulaCount += ParseWorksheetCell(cellEl, sharedStrings, cells, rowValues);
        }

        if (cells.Count > 0)
        {
            tableRows.Add(new TableRowNode(cells));
            structuredRows.Add(StructuredValue.FromArray(rowValues));
        }

        return formulaCount;
    }

    private static int ParseWorksheetCell(
        XElement cellEl,
        IReadOnlyList<string> sharedStrings,
        List<TableCellNode> cells,
        List<StructuredValue> rowValues)
    {
        var formulaText = cellEl.Element(SmlNs + "f")?.Value;
        var hasFormula = !string.IsNullOrWhiteSpace(formulaText);
        var (display, structuredCell) = ResolveCellValue(cellEl, sharedStrings);

        var attrs = hasFormula
            ? new[] { new DocumentProperty("formula", formulaText!) }
            : null;

        var cellBlocks = string.IsNullOrEmpty(display)
            ? Array.Empty<BlockNode>()
            : new BlockNode[] { new ParagraphNode([new TextRunNode(display)], attributes: attrs) };

        cells.Add(new TableCellNode(cellBlocks));
        rowValues.Add(structuredCell);
        return hasFormula ? 1 : 0;
    }

    private static (string Display, StructuredValue Structured) ResolveCellValue(
        XElement cellEl,
        IReadOnlyList<string> sharedStrings)
    {
        var cellType = cellEl.Attribute("t")?.Value;
        var rawVal = cellEl.Element(SmlNs + "v")?.Value;

        if (cellType == "s" &&
            int.TryParse(rawVal, NumberStyles.Integer, CultureInfo.InvariantCulture, out var idx) &&
            idx >= 0 &&
            idx < sharedStrings.Count)
        {
            var shared = sharedStrings[idx];
            return (shared, StructuredValue.FromString(shared));
        }

        if (cellType == "inlineStr")
        {
            var inline = cellEl.Element(SmlNs + "is")?.Value ?? string.Empty;
            return (inline, StructuredValue.FromString(inline));
        }

        if (cellType == "b")
        {
            var boolVal = rawVal == "1";
            return (boolVal ? "true" : "false", StructuredValue.FromBoolean(boolVal));
        }

        if (cellType == "str")
        {
            var text = rawVal ?? string.Empty;
            return (text, StructuredValue.FromString(text));
        }

        if (!string.IsNullOrWhiteSpace(rawVal))
        {
            return (rawVal, StructuredValue.FromNumber(rawVal));
        }

        return (string.Empty, StructuredValue.Null);
    }
}
