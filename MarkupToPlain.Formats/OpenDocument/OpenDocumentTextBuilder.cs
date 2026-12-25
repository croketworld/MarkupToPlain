using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.OpenDocument;

/// <summary>Turns the blocks of a document into the XML that text files and slides share.</summary>
internal sealed class OpenDocumentTextBuilder(Document document, ConversionOptions options, string? slideStyle = null)
{
    private static readonly XNamespace TextNs = OpenDocumentMetadataHelper.TextNs;
    private static readonly XNamespace TableNs = OpenDocumentMetadataHelper.TableNs;

    private readonly HashSet<string> _usedNotes = new(StringComparer.Ordinal);

    public DocumentNotes Notes { get; } = new(document, options);

    public IEnumerable<XElement> Build(IReadOnlyList<BlockNode> blocks, string style = "Text_20_body") => blocks.SelectMany(b => Build(b, style));

    public XElement Paragraph(IReadOnlyList<InlineNode> inlines, string style)
    {
        var element = new XElement(TextNs + "p", new XAttribute(TextNs + "style-name", slideStyle is null || style == "Titulo" ? style : slideStyle));
        AddInlines(element, inlines);
        return element;
    }

    private IEnumerable<XElement> Build(BlockNode block, string style)
    {
        switch (block)
        {
            case SectionNode section:
                return string.IsNullOrWhiteSpace(section.Title)
                    ? Build(section.Children, style)
                    : Build([new HeadingNode(2, [new TextRunNode(section.Title)]), .. section.Children], style);
            case HeadingNode heading when slideStyle is not null:
                return [Paragraph([new StrongNode(heading.Inlines)], style)];
            case HeadingNode heading:
                var level = OpenDocumentXml.Text(heading.Level);
                var element = new XElement(TextNs + "h", new XAttribute(TextNs + "style-name", "Heading_20_" + level), new XAttribute(TextNs + "outline-level", level));
                AddInlines(element, heading.Inlines);
                return [element];
            case ParagraphNode paragraph:
                return [Paragraph(paragraph.Inlines, style)];
            case BlockQuoteNode quote:
                return Build(quote.Children, "Quotations");
            case CodeBlockNode code:
                return BuildCode(code.Code);
            case UnknownNode unknown:
                return BuildCode(unknown.RawText);
            case ThematicBreakNode when slideStyle is null:
                return [Paragraph([], "Horizontal_20_Line")];
            case ListNode list:
                return [BuildList(list, style, isNested: false)];
            case TableNode table when slideStyle is null:
                var result = new List<XElement>();
                if (!string.IsNullOrWhiteSpace(table.Caption))
                {
                    result.Add(Paragraph([new EmphasisNode([new TextRunNode(table.Caption)])], style));
                }

                result.Add(BuildTable(table));
                return result;
            case TableNode table:
                // Inside the text of a slide there is no place for a table.
                return table.Rows.Select(r => Paragraph([.. r.Cells.SelectMany(static c => c.Blocks.OfType<ParagraphNode>()).SelectMany(static p => p.Inlines.Append(new TextRunNode(" ")))], style));
            default:
                return [];
        }
    }

    public XElement BuildTable(TableNode table)
    {
        var grid = DocumentContent.ToGrid(table);
        var covered = FindCovered(grid);
        var element = new XElement(TableNs + "table",
            new XElement(TableNs + "table-column", new XAttribute(TableNs + "number-columns-repeated", grid.Count == 0 ? 1 : Math.Max(1, grid[0].Count))));
        XElement? headers = null;
        for (var r = 0; r < grid.Count; r++)
        {
            var isHeader = table.Rows[r].IsHeader || (table.Rows[r].Cells.Count > 0 && table.Rows[r].Cells.All(static c => c.IsHeader));
            var row = new XElement(TableNs + "table-row", grid[r].Select((cell, c) => BuildCell(cell, covered.Contains((r, c)), isHeader, grid.Count - r)));
            if (isHeader && slideStyle is null && element.Elements(TableNs + "table-row").FirstOrDefault() is null)
            {
                if (headers is null)
                {
                    headers = new XElement(TableNs + "table-header-rows");
                    element.Add(headers);
                }

                headers.Add(row);
            }
            else
            {
                element.Add(row);
            }
        }

        return element;
    }

    private static HashSet<(int Row, int Column)> FindCovered(List<List<TableCellNode?>> grid)
    {
        var covered = new HashSet<(int, int)>();
        for (var r = 0; r < grid.Count; r++)
        {
            for (var c = 0; c < grid[r].Count; c++)
            {
                for (var i = 0; grid[r][c] is { } cell && i < cell.RowSpan * cell.ColumnSpan; i++)
                {
                    covered.Add((r + (i / cell.ColumnSpan), c + (i % cell.ColumnSpan)));
                }

                if (grid[r][c] is not null)
                {
                    covered.Remove((r, c));
                }
            }
        }

        return covered;
    }

    private XElement BuildCell(TableCellNode? cell, bool isCovered, bool isHeader, int rowsLeft)
    {
        if (isCovered)
        {
            return new XElement(TableNs + "covered-table-cell");
        }

        var element = new XElement(TableNs + "table-cell", new XAttribute(TableNs + "style-name", slideStyle is null ? "Celda" : "CeldaDiapositiva"), new XAttribute(OpenDocumentMetadataHelper.OfficeNs + "value-type", "string"));
        if (cell is { ColumnSpan: > 1 } or { RowSpan: > 1 })
        {
            element.Add(
                new XAttribute(TableNs + "number-columns-spanned", cell.ColumnSpan),
                new XAttribute(TableNs + "number-rows-spanned", Math.Min(cell.RowSpan, rowsLeft)));
        }

        var style = isHeader || cell?.IsHeader == true ? "Table_20_Heading" : "Table_20_Contents";
        var blocks = cell?.Blocks ?? [];
        if (slideStyle is not null && style == "Table_20_Heading")
        {
            blocks = [.. blocks.Select(static b => b is ParagraphNode p ? new ParagraphNode([new StrongNode(p.Inlines)]) : b)];
        }

        element.Add(blocks.Count == 0 ? Paragraph([], style) : Build(blocks, style));
        return element;
    }

    private IEnumerable<XElement> BuildCode(string code) =>
        code.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n').Select(line =>
        {
            var element = new XElement(TextNs + "p", new XAttribute(TextNs + "style-name", slideStyle ?? "Preformatted_20_Text"));
            if (slideStyle is null)
            {
                AddText(element, line, keepSpaces: true);
            }
            else
            {
                var span = Span("Source_20_Text");
                AddText(span, line, keepSpaces: true);
                element.Add(span);
            }

            return element;
        });

    private XElement BuildList(ListNode list, string style, bool isNested)
    {
        var element = new XElement(TextNs + "list");
        if (!isNested || list.IsOrdered)
        {
            element.Add(new XAttribute(TextNs + "style-name", list.IsOrdered ? "L2" : "L1"));
        }
        else
        {
            element.Add(new XAttribute(TextNs + "style-name", "L1"));
        }

        for (var i = 0; i < list.Items.Count; i++)
        {
            var source = list.Items[i];
            var item = new XElement(TextNs + "list-item");
            if (i == 0 && list.IsOrdered && list.StartNumber != 1)
            {
                item.Add(new XAttribute(TextNs + "start-value", list.StartNumber));
            }

            var children = source.Children;
            if (source.IsChecked is { } isChecked)
            {
                var text = children is [ParagraphNode first, ..] ? first.Inlines : [];
                children = [new ParagraphNode([new TextRunNode(isChecked ? "☑ " : "☐ "), .. text]), .. children.Skip(text.Count > 0 ? 1 : 0)];
            }

            item.Add(children.SelectMany(child => child is ListNode nested ? [BuildList(nested, style, isNested: true)] : Build(child, style)));
            element.Add(item);
        }

        return element;
    }

    private void AddInlines(XElement parent, IReadOnlyList<InlineNode> inlines)
    {
        foreach (var inline in inlines)
        {
            AddInline(parent, inline);
        }
    }

    private void AddInline(XElement parent, InlineNode inline)
    {
        switch (inline)
        {
            case TextRunNode text:
                foreach (var (piece, note) in Notes.Split(text.Text))
                {
                    AddText(parent, piece, keepSpaces: false);
                    AddNote(parent, note);
                }

                break;
            case StrongNode strong:
                AddSpan(parent, "Strong_20_Emphasis", strong.Inlines);
                break;
            case EmphasisNode emphasis:
                AddSpan(parent, "Emphasis", emphasis.Inlines);
                break;
            case CodeSpanNode code:
                var span = Span("Source_20_Text");
                AddText(span, code.Code, keepSpaces: true);
                parent.Add(span);
                break;
            case LinkNode link:
                var anchor = new XElement(TextNs + "a",
                    new XAttribute(OpenDocumentMetadataHelper.XlinkNs + "type", "simple"),
                    new XAttribute(OpenDocumentMetadataHelper.XlinkNs + "href", link.Target),
                    new XAttribute(TextNs + "style-name", "Internet_20_link"));
                if (slideStyle is null)
                {
                    AddInlines(anchor, link.Inlines);
                }
                else
                {
                    AddText(anchor, string.Concat(link.Inlines.Select(CodeParagraph.PlainText)), keepSpaces: false);
                }

                parent.Add(anchor);
                break;
            case ImageNode image when options.IncludeImageAlternatives:
                AddText(parent, image.AlternativeText ?? string.Empty, keepSpaces: false);
                break;
            case InlineMathNode math:
                AddSpan(parent, "Emphasis", [new TextRunNode(math.Expression)]);
                break;
            case LineBreakNode { IsHard: true }:
                parent.Add(new XElement(TextNs + "line-break"));
                break;
            case LineBreakNode:
                AddText(parent, " ", keepSpaces: false);
                break;
        }
    }

    private void AddSpan(XElement parent, string style, IReadOnlyList<InlineNode> inlines)
    {
        var span = Span(style);
        AddInlines(span, inlines);
        parent.Add(span);
    }

    /// <summary>Presentation programs only follow the styles that the content itself defines.</summary>
    private XElement Span(string style) =>
        new(TextNs + "span", new XAttribute(TextNs + "style-name", slideStyle is null ? style : style switch
        {
            "Strong_20_Emphasis" => "Negrita",
            "Emphasis" => "Cursiva",
            _ => "Codigo"
        }));

    /// <summary>Repeated spaces and tabs have elements of their own; control characters are not allowed in XML.</summary>
    private static void AddText(XElement parent, string text, bool keepSpaces)
    {
        var pending = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var character = text[i] is '\r' or '\n' ? ' ' : text[i];
            if (character == '\t')
            {
                Flush();
                parent.Add(new XElement(TextNs + "tab"));
            }
            else if (character == ' ' && keepSpaces && (i == 0 || text[i - 1] == ' '))
            {
                Flush();
                parent.Add(new XElement(TextNs + "s"));
            }
            else if (character >= ' ' && character is not ('\uFFFE' or '\uFFFF') && !IsLoneSurrogate(text, i))
            {
                pending.Append(character);
            }
        }

        Flush();

        void Flush()
        {
            if (pending.Length > 0)
            {
                parent.Add(new XText(pending.ToString()));
                pending.Clear();
            }
        }
    }

    private static bool IsLoneSurrogate(string text, int index) =>
        char.IsHighSurrogate(text[index]) ? index + 1 >= text.Length || !char.IsLowSurrogate(text[index + 1])
        : char.IsLowSurrogate(text[index]) && (index == 0 || !char.IsHighSurrogate(text[index - 1]));

    private void AddNote(XElement parent, DocumentNotes.Note? note)
    {
        if (note is null)
        {
            return;
        }

        var number = OpenDocumentXml.Text(note.Number);
        if (slideStyle is not null)
        {
            parent.Add(new XText($"[{number}]"));
            return;
        }

        var kind = note.IsEndnote ? "endnote" : "footnote";
        if (!_usedNotes.Add(note.Label))
        {
            parent.Add(new XElement(TextNs + "span", new XAttribute(TextNs + "style-name", "Volado"), new XElement(TextNs + "note-ref",
                new XAttribute(TextNs + "note-class", kind),
                new XAttribute(TextNs + "reference-format", "text"),
                new XAttribute(TextNs + "ref-name", "ftn" + number),
                number)));
            return;
        }

        parent.Add(new XElement(TextNs + "note",
            new XAttribute(TextNs + "id", "ftn" + number),
            new XAttribute(TextNs + "note-class", kind),
            new XElement(TextNs + "note-citation", number),
            new XElement(TextNs + "note-body", Build(note.Blocks, "Footnote"))));
    }
}