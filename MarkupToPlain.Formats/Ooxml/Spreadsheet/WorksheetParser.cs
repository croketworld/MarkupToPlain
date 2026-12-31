using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using System.Xml.Linq;

namespace MarkupToPlain.Formats.Ooxml.Spreadsheet;

/// <summary>Reads the cells of one worksheet, keeping each one in its column.</summary>
internal sealed class WorksheetParser(
    IReadOnlyList<string> sharedStrings,
    SpreadsheetFormats formats,
    IReadOnlyDictionary<string, OoxmlRelationship> relationships)
{
    private const int LastColumn = 16384;

    private readonly Dictionary<string, string> _links = new(StringComparer.Ordinal);

    public List<TableRowNode> Rows { get; } = [];

    public List<StructuredValue> Values { get; } = [];

    public int Formulas { get; private set; }

    public int FormulasWithoutValue { get; private set; }

    /// <summary>Joins the text of a string, without the phonetic guides that some languages add to it.</summary>
    public static string ReadText(XElement element) =>
        string.Concat(element.Descendants()
            .Where(static e => e.Name.LocalName == "t" && e.Parent?.Name.LocalName != "rPh")
            .Select(static t => t.Value));

    public void Read(XElement worksheet)
    {
        foreach (var link in worksheet.Descendants().Where(static e => e.Name.LocalName == "hyperlink"))
        {
            var id = link.Attributes().FirstOrDefault(static a => a.Name.LocalName == "id")?.Value;
            if (id is not null && relationships.TryGetValue(id, out var relationship) && link.Attribute("ref")?.Value is { } reference)
            {
                _links[reference] = relationship.Target;
            }
        }

        foreach (var row in worksheet.Elements().Where(static e => e.Name.LocalName == "sheetData").Elements())
        {
            ReadRow(row);
        }
    }

    private void ReadRow(XElement row)
    {
        var cells = new List<TableCellNode>();
        var values = new List<StructuredValue>();
        var filled = 0;
        foreach (var cell in row.Elements().Where(static e => e.Name.LocalName == "c"))
        {
            var reference = cell.Attribute("r")?.Value;
            var column = ColumnOf(reference) ?? cells.Count;
            while (cells.Count < column)
            {
                cells.Add(new TableCellNode([]));
                values.Add(StructuredValue.Null);
            }

            AddCell(cell, reference, cells, values);
            filled = cells[^1].Blocks.Count > 0 ? cells.Count : filled;
        }

        if (filled > 0)
        {
            Rows.Add(new TableRowNode(cells.GetRange(0, filled)));
            Values.Add(StructuredValue.FromArray(values.GetRange(0, filled)));
        }
    }

    private void AddCell(XElement cell, string? reference, List<TableCellNode> cells, List<StructuredValue> values)
    {
        var formula = Child(cell, "f")?.Value;
        var hasFormula = Child(cell, "f") is not null;
        Formulas += hasFormula ? 1 : 0;
        // Programs that only write the file do not calculate it. An empty text is a value.
        FormulasWithoutValue += hasFormula && string.IsNullOrEmpty(Child(cell, "v")?.Value) && cell.Attribute("t")?.Value != "str" ? 1 : 0;
        var (display, value) = Resolve(cell);
        values.Add(value);
        if (string.IsNullOrEmpty(display))
        {
            cells.Add(new TableCellNode([]));
            return;
        }

        InlineNode inline = new TextRunNode(display);
        if (reference is not null && _links.TryGetValue(reference, out var target))
        {
            inline = new LinkNode(target, [inline]);
        }

        cells.Add(new TableCellNode([new ParagraphNode([inline], attributes: string.IsNullOrWhiteSpace(formula) ? null : [new DocumentProperty("formula", formula)])]));
    }

    private (string Display, StructuredValue Value) Resolve(XElement cell)
    {
        var raw = Child(cell, "v")?.Value ?? string.Empty;
        switch (cell.Attribute("t")?.Value)
        {
            case "s":
                var isKnown = int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < sharedStrings.Count;
                return FromText(isKnown ? sharedStrings[index] : string.Empty);
            case "inlineStr":
                return FromText(Child(cell, "is") is { } inline ? ReadText(inline) : string.Empty);
            case "b":
                return (raw == "1" ? "true" : "false", StructuredValue.FromBoolean(raw == "1"));
            case "str" or "e" or "d":
                return FromText(raw);
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            return (string.Empty, StructuredValue.Null);
        }

        var display = formats.Display(raw, cell.Attribute("s")?.Value);
        var isNumber = double.TryParse(display, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
        return (display, isNumber ? StructuredValue.FromNumber(display) : StructuredValue.FromString(display));
    }

    private static (string Display, StructuredValue Value) FromText(string text) => (text, StructuredValue.FromString(text));

    private static XElement? Child(XElement element, string name) => element.Elements().FirstOrDefault(e => e.Name.LocalName == name);

    private static int? ColumnOf(string? reference)
    {
        var column = 0;
        foreach (var letter in reference ?? string.Empty)
        {
            if (!char.IsAsciiLetterUpper(letter))
            {
                break;
            }

            column = (column * 26) + letter - 'A' + 1;
            if (column > LastColumn)
            {
                return null;
            }
        }

        return column == 0 ? null : column - 1;
    }
}