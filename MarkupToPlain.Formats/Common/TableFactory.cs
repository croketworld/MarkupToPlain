using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Common;

/// <summary>Builds tables from rows of text.</summary>
internal static class TableFactory
{
    public static TableNode Create(
        IReadOnlyList<IReadOnlyList<string>> rows,
        int headerRows,
        Func<string, List<InlineNode>> parseInlines,
        string? caption = null) =>
        new(rows.Select((row, index) => CreateRow(row, index < headerRows, parseInlines)).ToArray(), caption);

    private static TableRowNode CreateRow(IReadOnlyList<string> cells, bool isHeader, Func<string, List<InlineNode>> parseInlines) =>
        new(cells.Select(cell => CreateCell(cell, isHeader, parseInlines)).ToArray(), isHeader);

    private static TableCellNode CreateCell(string text, bool isHeader, Func<string, List<InlineNode>> parseInlines) =>
        new(string.IsNullOrWhiteSpace(text) ? [] : [new ParagraphNode(parseInlines(text.Trim()))], isHeader);
}