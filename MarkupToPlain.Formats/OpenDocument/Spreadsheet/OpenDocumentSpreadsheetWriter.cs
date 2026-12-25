using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Text;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.OpenDocument.Spreadsheet;

/// <summary>Serializes tables or structured rows from an intermediate <see cref="Document"/> into OpenDocument Spreadsheet (.ods).</summary>
public sealed partial class OpenDocumentSpreadsheetWriter : IFormatWriter
{
    private const string OdsMimeType = "application/vnd.oasis.opendocument.spreadsheet";

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OpenDocumentSpreadsheetReader.OdsDescriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        var (tables, others) = Count(document.Blocks);
        return tables > 0 && others > 0
            ? new LossReport([new LossItem("TextOutsideTables", "A spreadsheet only keeps the tables of the document.", others)])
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

        var sheets = new List<XElement>();
        AddSheets(DocumentContent.GetBlocks(document), null, sheets, options);
        if (sheets.Count == 0)
        {
            var lines = PlainTextWriter.Render(document, PlainTextWriterOptions.FromConversionOptions(options)).ReplaceLineEndings("\n").Split('\n');
            sheets.Add(CreateSheet("Sheet1", lines.Select(static line => CreateRow([line]))));
        }

        await OpenDocumentMetadataHelper
            .WriteOdfPackageAsync(output.Stream, OdsMimeType, OpenDocumentXml.Content("spreadsheet", sheets), document.Metadata, cancellationToken)
            .ConfigureAwait(false);
        return new FormatWriteResult(true);
    }

    private static (int Tables, int Others) Count(IReadOnlyList<BlockNode> blocks)
    {
        var (tables, others) = (0, 0);
        foreach (var block in blocks)
        {
            var (moreTables, moreOthers) = block is SectionNode section ? Count(section.Children) : block is TableNode ? (1, 0) : (0, 1);
            tables += moreTables;
            others += moreOthers;
        }

        return (tables, others);
    }

    private static void AddSheets(IReadOnlyList<BlockNode> blocks, string? title, List<XElement> sheets, ConversionOptions options)
    {
        foreach (var block in blocks)
        {
            if (block is SectionNode section)
            {
                AddSheets(section.Children, section.Title ?? title, sheets, options);
            }
            else if (block is TableNode table)
            {
                var rows = DocumentContent.ToGrid(table).Select(row => CreateRow(row.Select(cell => RenderCell(cell, options))));
                sheets.Add(CreateSheet(CreateName(table.Caption ?? title, sheets), rows));
            }
        }
    }

    /// <summary>Spreadsheets forbid some characters in the names of the sheets, and two with the same name.</summary>
    private static string CreateName(string? wanted, List<XElement> sheets)
    {
        var clean = new string((wanted ?? string.Empty).Where(static c => !"[]*?:/\\'".Contains(c, StringComparison.Ordinal)).Take(28).ToArray()).Trim();
        var name = clean.Length == 0 ? "Sheet" + OpenDocumentXml.Text(sheets.Count + 1) : clean;
        var number = 2;
        while (sheets.Exists(s => string.Equals(s.Attribute(OpenDocumentMetadataHelper.TableNs + "name")?.Value, name, StringComparison.OrdinalIgnoreCase)))
        {
            name = $"{clean} {OpenDocumentXml.Text(number++)}".Trim();
        }

        return name;
    }

    private static XElement CreateSheet(string name, IEnumerable<XElement> rows) =>
        new(OpenDocumentMetadataHelper.TableNs + "table", new XAttribute(OpenDocumentMetadataHelper.TableNs + "name", name), rows);

    private static XElement CreateRow(IEnumerable<string> cells) => new(OpenDocumentMetadataHelper.TableNs + "table-row", cells.Select(CreateCell));

    private static string RenderCell(TableCellNode? cell, ConversionOptions options) =>
        cell is null ? string.Empty : PlainTextWriter.Render(new Document(cell.Blocks), PlainTextWriterOptions.FromConversionOptions(options)).Trim();

    private static XElement CreateCell(string text)
    {
        if (text.Length == 0)
        {
            return new XElement(OpenDocumentMetadataHelper.TableNs + "table-cell");
        }

        // Codes such as 007 or 1,20 stay as text: only numbers written in full are numbers.
        var cell = new XElement(OpenDocumentMetadataHelper.TableNs + "table-cell",
            NumberPattern().IsMatch(text)
                ? [new XAttribute(OpenDocumentMetadataHelper.OfficeNs + "value-type", "float"), new XAttribute(OpenDocumentMetadataHelper.OfficeNs + "value", text)]
                : new object[] { new XAttribute(OpenDocumentMetadataHelper.OfficeNs + "value-type", "string") });
        cell.Add(text.ReplaceLineEndings("\n").Split('\n').Select(static line => new XElement(OpenDocumentMetadataHelper.TextNs + "p", CleanLine(line))));
        return cell;
    }

    private static string CleanLine(string line) => string.Concat(line.Where(XmlConvert.IsXmlChar));

    [GeneratedRegex(@"^-?(?:0|[1-9]\d{0,14})(?:\.\d{1,10})?$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();
}