using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Text;

namespace MarkupToPlain.Formats.OpenDocument.Spreadsheet;

/// <summary>Serializes tables or structured rows from an intermediate <see cref="Document"/> into OpenDocument Spreadsheet (.ods).</summary>
public sealed class OpenDocumentSpreadsheetWriter : IFormatWriter
{
    private const string OdsMimeType = "application/vnd.oasis.opendocument.spreadsheet";

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OpenDocumentSpreadsheetReader.OdsDescriptor;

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

        var spreadsheet = new XElement(OpenDocumentMetadataHelper.OfficeNs + "spreadsheet");
        var tablesAdded = 0;

        CollectTables(document.Blocks, spreadsheet, ref tablesAdded);
        AppendFallbackTableIfEmpty(document, options, spreadsheet, tablesAdded);

        var contentDoc = new XDocument(
            new XElement(OpenDocumentMetadataHelper.OfficeNs + "document-content",
                new XAttribute(XNamespace.Xmlns + "office", OpenDocumentMetadataHelper.OfficeNs.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "text", OpenDocumentMetadataHelper.TextNs.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "table", OpenDocumentMetadataHelper.TableNs.NamespaceName),
                new XAttribute(OpenDocumentMetadataHelper.OfficeNs + "version", "1.4"),
                new XElement(OpenDocumentMetadataHelper.OfficeNs + "body", spreadsheet)));

        await OpenDocumentMetadataHelper
            .WriteOdfPackageAsync(output.Stream, OdsMimeType, contentDoc, document.Metadata, cancellationToken)
            .ConfigureAwait(false);

        return new FormatWriteResult(true);
    }

    private static void AppendFallbackTableIfEmpty(
        Document document,
        ConversionOptions options,
        XElement spreadsheet,
        int tablesAdded)
    {
        if (tablesAdded > 0)
        {
            return;
        }

        var fallbackTable = new XElement(
            OpenDocumentMetadataHelper.TableNs + "table",
            new XAttribute(OpenDocumentMetadataHelper.TableNs + "name", "Sheet1"));
        var plain = PlainTextWriter.Render(document, PlainTextWriterOptions.FromConversionOptions(options));
        var lines = plain.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            fallbackTable.Add(BuildSingleCellRow(lines[i]));
        }

        spreadsheet.Add(fallbackTable);
    }

    private static XElement BuildSingleCellRow(string text) =>
        new(
            OpenDocumentMetadataHelper.TableNs + "table-row",
            BuildStringCell(text));

    private static void CollectTables(IReadOnlyList<BlockNode> blocks, XElement spreadsheet, ref int tableIndex)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            CollectBlockTables(blocks[i], spreadsheet, ref tableIndex);
        }
    }

    private static void CollectBlockTables(BlockNode block, XElement spreadsheet, ref int tableIndex)
    {
        if (block is TableNode table)
        {
            tableIndex++;
            spreadsheet.Add(BuildOdsTableElement(table, tableIndex));
            return;
        }

        if (block is SectionNode section)
        {
            CollectTables(section.Children, spreadsheet, ref tableIndex);
        }
    }

    private static XElement BuildOdsTableElement(TableNode table, int tableIndex)
    {
        var name = !string.IsNullOrWhiteSpace(table.Caption)
            ? table.Caption
            : string.Concat("Sheet", tableIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var tbl = new XElement(
            OpenDocumentMetadataHelper.TableNs + "table",
            new XAttribute(OpenDocumentMetadataHelper.TableNs + "name", name));

        for (var r = 0; r < table.Rows.Count; r++)
        {
            tbl.Add(BuildOdsRow(table.Rows[r]));
        }

        return tbl;
    }

    private static XElement BuildOdsRow(TableRowNode row)
    {
        var tr = new XElement(OpenDocumentMetadataHelper.TableNs + "table-row");
        for (var c = 0; c < row.Cells.Count; c++)
        {
            tr.Add(BuildStringCell(RenderCellText(row.Cells[c])));
        }

        return tr;
    }

    private static string RenderCellText(TableCellNode cell)
    {
        var sb = new StringBuilder();
        for (var b = 0; b < cell.Blocks.Count; b++)
        {
            var doc = new Document([cell.Blocks[b]]);
            sb.Append(PlainTextWriter.Render(doc).Trim());
        }

        return sb.ToString();
    }

    private static XElement BuildStringCell(string value) =>
        new(
            OpenDocumentMetadataHelper.TableNs + "table-cell",
            new XAttribute(OpenDocumentMetadataHelper.OfficeNs + "value-type", "string"),
            new XElement(OpenDocumentMetadataHelper.TextNs + "p", value));
}
