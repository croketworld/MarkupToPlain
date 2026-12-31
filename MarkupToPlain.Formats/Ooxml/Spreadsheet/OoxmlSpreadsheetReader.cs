using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Ooxml.Spreadsheet;

/// <summary>Reads OOXML SpreadsheetML (.xlsx) workbooks safely without evaluating formulas or macros.</summary>
public sealed class OoxmlSpreadsheetReader : IFormatReader
{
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

        var (opened, diagnostics) = await OoxmlPackage.OpenAsync(input, options, cancellationToken).ConfigureAwait(false);
        if (opened is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        using var package = opened;
        var (root, path) = await package.ReadMainAsync("xl/workbook.xml", "XLSX").ConfigureAwait(false);
        if (root is null)
        {
            return new FormatReadResult(null, diagnostics, package.Losses);
        }

        var relationships = await package.ReadRelationshipsAsync(path).ConfigureAwait(false);
        var strings = await package.ReadAsync(FindPart(relationships, "/sharedStrings")).ConfigureAwait(false);
        var sharedStrings = strings?.Elements().Where(static e => e.Name.LocalName == "si").Select(WorksheetParser.ReadText).ToArray() ?? [];
        var uses1904 = root.Elements().FirstOrDefault(static e => e.Name.LocalName == "workbookPr")?.Attribute("date1904")?.Value is "1" or "true";
        var formats = new SpreadsheetFormats(await package.ReadAsync(FindPart(relationships, "/styles")).ConfigureAwait(false), uses1904);

        var blocks = new List<BlockNode>();
        var sheets = new List<KeyValuePair<string, StructuredValue>>();
        var formulas = 0;
        var formulasWithoutValue = 0;
        foreach (var sheet in SelectSheets(root, options, package.Losses))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = sheet.Attribute("name")?.Value ?? "Sheet";
            var id = sheet.Attributes().FirstOrDefault(static a => a.Name.LocalName == "id")?.Value;
            var part = id is not null && relationships.TryGetValue(id, out var relationship) ? relationship.Target : null;
            var worksheet = await package.ReadAsync(part).ConfigureAwait(false);
            if (worksheet is null)
            {
                continue;
            }

            var parser = new WorksheetParser(sharedStrings, formats, await package.ReadRelationshipsAsync(part!).ConfigureAwait(false));
            parser.Read(worksheet);
            formulas += parser.Formulas;
            formulasWithoutValue += parser.FormulasWithoutValue;
            blocks.Add(new SectionNode([new TableNode(parser.Rows)], name));
            sheets.Add(new KeyValuePair<string, StructuredValue>(name, StructuredValue.FromArray(parser.Values)));
        }

        if (formulas > 0)
        {
            package.Losses.Add(new LossItem("Formulas", "Spreadsheet formulas are preserved as expressions and never recalculated.", formulas));
        }

        if (formulasWithoutValue > 0)
        {
            package.Losses.Add(new LossItem("FormulasWithoutValue", "Formulas whose result is not saved in the file are left blank.", formulasWithoutValue));
        }

        var metadata = await package.ReadMetadataAsync(XlsxDescriptor.Id).ConfigureAwait(false);
        return new FormatReadResult(new Document(blocks, metadata, structuredData: StructuredValue.FromObject(sheets)), diagnostics, package.Losses);
    }

    private static string? FindPart(Dictionary<string, OoxmlRelationship> relationships, string type) =>
        relationships.Values.FirstOrDefault(r => r.Type.EndsWith(type, StringComparison.Ordinal))?.Target;

    private static List<XElement> SelectSheets(XElement workbook, ConversionOptions options, List<LossItem> losses)
    {
        var sheets = workbook.Descendants().Where(static e => e.Name.LocalName == "sheet").ToList();
        if (options.FormatOptions.GetValueOrDefault("sheet") is { Length: > 0 } wanted)
        {
            return sheets.Where(s => string.Equals(s.Attribute("name")?.Value, wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (options.IncludeHiddenContent)
        {
            return sheets;
        }

        var visible = sheets.Where(static s => s.Attribute("state")?.Value is null or "visible").ToList();
        if (visible.Count < sheets.Count)
        {
            losses.Add(new LossItem("HiddenSheets", "Hidden sheets omitted because IncludeHiddenContent is false.", sheets.Count - visible.Count));
        }

        return visible;
    }
}
