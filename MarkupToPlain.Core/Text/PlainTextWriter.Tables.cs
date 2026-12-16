using System.Text;
using MarkupToPlain.Core.Documents.Blocks;

namespace MarkupToPlain.Core.Text;

public sealed partial class PlainTextWriter
{
    private static void RenderTable(
        StringBuilder builder,
        TableNode table,
        PlainTextWriterOptions options,
        int indentLevel)
    {
        if (!string.IsNullOrWhiteSpace(table.Caption))
        {
            AppendIndent(builder, indentLevel);
            builder.AppendLine(table.Caption);
        }

        var separator = options.Profile == PlainTextProfile.Accessible ? " | " : " ";
        for (var rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
        {
            RenderTableRow(builder, table.Rows[rowIndex], options, indentLevel, separator);
        }
    }

    private static void RenderTableRow(
        StringBuilder builder,
        TableRowNode row,
        PlainTextWriterOptions options,
        int indentLevel,
        string separator)
    {
        AppendIndent(builder, indentLevel);
        for (var cellIndex = 0; cellIndex < row.Cells.Count; cellIndex++)
        {
            RenderTableCell(builder, row.Cells[cellIndex], options, cellIndex > 0 ? separator : string.Empty);
        }

        builder.AppendLine();
    }

    private static void RenderTableCell(
        StringBuilder builder,
        TableCellNode cell,
        PlainTextWriterOptions options,
        string leadingSeparator)
    {
        if (leadingSeparator.Length > 0)
        {
            builder.Append(leadingSeparator);
        }

        var cellBuilder = new StringBuilder();
        RenderBlocks(cellBuilder, cell.Blocks, options, 0);
        var cellText = InlineWhitespaceRegex().Replace(cellBuilder.ToString().ReplaceLineEndings(" "), " ").Trim();
        builder.Append(cellText);
    }
}
