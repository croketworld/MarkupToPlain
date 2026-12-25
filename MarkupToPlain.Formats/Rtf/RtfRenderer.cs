using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Rtf;

/// <summary>Writes RTF that word processors open with its headings, lists, tables, links, and notes.</summary>
internal sealed class RtfRenderer(Document document, ConversionOptions options)
{
    private const int PageWidth = 9000;
    private const int Step = 360;

    private static readonly int[] HeadingSizes = [36, 30, 26, 24, 22, 22];

    private readonly StringBuilder _output = new();
    private readonly DocumentNotes _notes = new(document, options);
    private readonly HashSet<string> _usedNotes = new(StringComparer.Ordinal);

    public string Render()
    {
        _output.Append("{\\rtf1\\ansi\\ansicpg1252\\uc1\\deff0{\\fonttbl{\\f0\\fswiss\\fcharset0 Calibri;}{\\f1\\fmodern\\fcharset0 Consolas;}}\n");
        _output.Append("{\\colortbl;\\red5\\green99\\blue193;}\n{\\stylesheet{\\s0\\f0\\fs22 Normal;}");
        for (var level = 1; level <= HeadingSizes.Length; level++)
        {
            _output.Append(CultureInfo.InvariantCulture, $"{{\\s{level}\\outlinelevel{level - 1}\\keepn\\b\\f0\\fs{HeadingSizes[level - 1]} heading {level};}}");
        }

        _output.Append("{\\s7\\li720\\f0\\fs22 Quote;}{\\s8\\f1\\fs20 Preformatted Text;}}\n{\\info");
        AddInfo("title", document.Metadata.Title);
        AddInfo("author", document.Metadata.Author);
        _output.Append("}\n");
        AddBlocks(DocumentContent.GetBlocks(document), new Place(0, false, "\\s0"));
        return _output.Append('}').ToString();
    }

    private static string Escape(string text)
    {
        var output = new StringBuilder(text.Length);
        foreach (var character in text.ReplaceLineEndings(" "))
        {
            _ = character switch
            {
                '\\' or '{' or '}' => output.Append('\\').Append(character),
                '\t' => output.Append("\\tab "),
                '\u00A0' => output.Append("\\~"),
                < ' ' => output,
                > '~' => output.Append(CultureInfo.InvariantCulture, $"\\u{unchecked((short)character)} ?"),
                _ => output.Append(character)
            };
        }

        return output.ToString();
    }

    private void AddInfo(string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            _output.Append("{\\").Append(name).Append(' ').Append(Escape(value)).Append('}');
        }
    }

    private void AddBlocks(IReadOnlyList<BlockNode> blocks, Place place)
    {
        foreach (var block in blocks)
        {
            AddBlock(block, place);
        }
    }

    private void AddBlock(BlockNode block, Place place)
    {
        switch (block)
        {
            case SectionNode section:
                if (!string.IsNullOrWhiteSpace(section.Title))
                {
                    AddBlock(new HeadingNode(2, [new TextRunNode(section.Title)]), place);
                }

                AddBlocks(section.Children, place);
                break;
            case HeadingNode heading:
                var size = HeadingSizes[heading.Level - 1].ToString(CultureInfo.InvariantCulture);
                AddParagraph(heading.Inlines, place, $"\\s{heading.Level.ToString(CultureInfo.InvariantCulture)}\\outlinelevel{(heading.Level - 1).ToString(CultureInfo.InvariantCulture)}\\keepn\\sb240\\b\\fs{size}");
                break;
            case ParagraphNode paragraph:
                AddParagraph(paragraph.Inlines, place, place.Style);
                break;
            case BlockQuoteNode quote:
                AddBlocks(quote.Children, place with { Indent = place.Indent + (Step * 2), Style = "\\s7" });
                break;
            case CodeBlockNode code:
                AddCode(code.Code, place);
                break;
            case UnknownNode unknown:
                AddCode(unknown.RawText, place);
                break;
            case ThematicBreakNode:
                Open(place, "\\brdrb\\brdrs\\brdrw10\\brsp20");
                Close();
                break;
            case ListNode list:
                AddList(list, place);
                break;
            case TableNode table when place.InTable:
                foreach (var row in table.Rows)
                {
                    AddParagraph([.. row.Cells.SelectMany(static c => c.Blocks.OfType<ParagraphNode>()).SelectMany(static p => p.Inlines.Append(new TextRunNode(" ")))], place, place.Style);
                }

                break;
            case TableNode table:
                AddTable(table);
                break;
        }
    }

    private void Open(Place place, string style, int firstLine = 0)
    {
        _output.Append("{\\pard").Append(place.InTable ? "\\intbl" : "\\sa160").Append("\\f0\\fs22").Append(style);
        if (place.Indent > 0)
        {
            _output.Append(CultureInfo.InvariantCulture, $"\\li{place.Indent}\\fi{firstLine}");
        }

        _output.Append(' ');
    }

    private void Close() => _output.Append("\\par}\n");

    private void AddParagraph(IReadOnlyList<InlineNode> inlines, Place place, string style)
    {
        Open(place, style);
        AddInlines(inlines);
        Close();
    }

    private void AddCode(string code, Place place)
    {
        Open(place, "\\s8\\f1\\fs20");
        _output.AppendJoin("\\line ", code.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n').Select(Escape));
        Close();
    }

    private void AddList(ListNode list, Place place)
    {
        var inner = place with { Indent = place.Indent + Step };
        for (var i = 0; i < list.Items.Count; i++)
        {
            var item = list.Items[i];
            var mark = list.IsOrdered ? (list.StartNumber + i).ToString(CultureInfo.InvariantCulture) + "." : "\\bullet ";
            var box = item.IsChecked switch { true => Escape("☑ "), false => Escape("☐ "), null => string.Empty };
            Open(inner, place.Style, -Step);
            _output.Append(mark).Append("\\tab ").Append(box);
            var hasText = item.Children is [ParagraphNode, ..];
            if (hasText)
            {
                AddInlines(((ParagraphNode)item.Children[0]).Inlines);
            }

            Close();
            AddBlocks(hasText ? [.. item.Children.Skip(1)] : item.Children, inner);
        }
    }

    private void AddTable(TableNode table)
    {
        if (!string.IsNullOrWhiteSpace(table.Caption))
        {
            AddParagraph([new TextRunNode(table.Caption)], new Place(0, false, "\\s0"), "\\s0\\keepn\\i");
        }

        var grid = DocumentContent.ToGrid(table);
        for (var r = 0; r < grid.Count; r++)
        {
            var isHeader = table.Rows[r].IsHeader || (table.Rows[r].Cells.Count > 0 && table.Rows[r].Cells.All(static c => c.IsHeader));
            _output.Append("\\trowd\\trgaph108").Append(isHeader ? "\\trhdr" : string.Empty);
            for (var c = 0; c < grid[r].Count; c++)
            {
                _output.Append("\\clbrdrt\\brdrs\\brdrw10\\clbrdrl\\brdrs\\brdrw10\\clbrdrb\\brdrs\\brdrw10\\clbrdrr\\brdrs\\brdrw10")
                    .Append(CultureInfo.InvariantCulture, $"\\cellx{PageWidth * (c + 1) / grid[r].Count}");
            }

            _output.Append('\n');
            foreach (var cell in grid[r])
            {
                AddCell(cell, isHeader);
            }

            _output.Append("\\row\n");
        }

        _output.Append("{\\pard\\sa80\\par}\n");
    }

    private void AddCell(TableCellNode? cell, bool isHeader)
    {
        var blocks = cell?.Blocks ?? [];
        if (blocks.Count > 0 && blocks[^1] is ParagraphNode last)
        {
            AddBlocks([.. blocks.Take(blocks.Count - 1)], new Place(0, true, "\\s0"));
            _output.Append("{\\pard\\intbl\\s0\\f0\\fs22").Append(isHeader ? "\\b " : " ");
            AddInlines(last.Inlines);
            _output.Append("\\cell}\n");
            return;
        }

        AddBlocks(blocks, new Place(0, true, "\\s0"));
        _output.Append("{\\pard\\intbl\\cell}\n");
    }

    private void AddInlines(IReadOnlyList<InlineNode> inlines)
    {
        foreach (var inline in inlines)
        {
            AddInline(inline);
        }
    }

    private void AddInline(InlineNode inline)
    {
        switch (inline)
        {
            case TextRunNode text:
                foreach (var (piece, note) in _notes.Split(text.Text))
                {
                    _output.Append(Escape(piece));
                    AddNote(note);
                }

                break;
            case StrongNode strong:
                AddGroup("\\b", strong.Inlines);
                break;
            case EmphasisNode emphasis:
                AddGroup("\\i", emphasis.Inlines);
                break;
            case CodeSpanNode code:
                _output.Append("{\\f1\\fs20 ").Append(Escape(code.Code)).Append('}');
                break;
            case LinkNode link:
                _output.Append("{\\field{\\*\\fldinst{HYPERLINK \"").Append(Escape(link.Target.Replace("\"", "%22", StringComparison.Ordinal))).Append("\"}}{\\fldrslt");
                AddGroup("\\ul\\cf1", link.Inlines);
                _output.Append("}}");
                break;
            case ImageNode image when options.IncludeImageAlternatives:
                _output.Append(Escape(image.AlternativeText ?? string.Empty));
                break;
            case InlineMathNode math:
                _output.Append("{\\i ").Append(Escape(math.Expression)).Append('}');
                break;
            case LineBreakNode lineBreak:
                _output.Append(lineBreak.IsHard ? "\\line " : " ");
                break;
        }
    }

    private void AddGroup(string style, IReadOnlyList<InlineNode> inlines)
    {
        _output.Append('{').Append(style).Append(' ');
        AddInlines(inlines);
        _output.Append('}');
    }

    private void AddNote(DocumentNotes.Note? note)
    {
        if (note is null)
        {
            return;
        }

        if (!_usedNotes.Add(note.Label))
        {
            _output.Append(CultureInfo.InvariantCulture, $"{{\\super {note.Number}}}");
            return;
        }

        _output.Append("{\\super\\chftn}{\\footnote").Append(note.IsEndnote ? "\\ftnalt" : string.Empty).Append("{\\super\\chftn} ");
        AddBlocks(note.Blocks, new Place(0, false, "\\s0"));
        _output.Append('}');
    }

    /// <summary>Where a block goes: its indent, whether it is inside a table, and the style of its paragraphs.</summary>
    private readonly record struct Place(int Indent, bool InTable, string Style);
}