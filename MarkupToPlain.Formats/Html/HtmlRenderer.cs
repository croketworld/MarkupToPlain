using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Html;

/// <summary>Writes semantic HTML5.</summary>
internal sealed class HtmlRenderer(Document document, ConversionOptions options)
{
    private readonly StringBuilder _output = new();
    private readonly DocumentNotes _notes = new(document, options);
    private readonly HashSet<string> _usedNotes = new(StringComparer.Ordinal);

    public string Render()
    {
        var metadata = document.Metadata;
        _output.Append("<!DOCTYPE html>\n<html");
        AddAttribute("lang", metadata.Language);
        _output.Append(">\n<head>\n  <meta charset=\"utf-8\" />\n  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />\n");
        AddMeta("author", metadata.Author);
        AddMeta("description", metadata.Description);
        var title = metadata.Title ?? document.Blocks.OfType<HeadingNode>().Select(static h => string.Concat(h.Inlines.Select(CodeParagraph.PlainText))).FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(title))
        {
            _output.Append("  <title>").Append(Encode(title)).Append("</title>\n");
        }

        _output.Append("</head>\n<body>\n");
        AddBlocks(DocumentContent.GetBlocks(document));
        AddNotes();
        return _output.Append("</body>\n</html>").ToString();
    }

    private static string Encode(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);

    private static string Id(DocumentNotes.Note note) => WebUtility.UrlEncode(note.Label);

    private void AddAttribute(string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            _output.Append(' ').Append(name).Append("=\"").Append(Encode(value)).Append('"');
        }
    }

    private void AddMeta(string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            _output.Append("  <meta name=\"").Append(name).Append("\" content=\"").Append(Encode(value)).Append("\" />\n");
        }
    }

    private void AddNotes()
    {
        var notes = _notes.All.ToArray();
        if (notes.Length == 0)
        {
            return;
        }

        _output.Append("<section class=\"footnotes\" role=\"doc-endnotes\">\n<hr />\n<ol>\n");
        foreach (var note in notes)
        {
            _output.Append("<li id=\"fn").Append(Id(note)).Append("\">");
            AddBlocks(note.Blocks);
            _output.Append("<a href=\"#fnref").Append(Id(note)).Append("\" class=\"footnote-back\" role=\"doc-backlink\">↩︎</a></li>\n");
        }

        _output.Append("</ol>\n</section>\n");
    }

    private void AddBlocks(IReadOnlyList<BlockNode> blocks)
    {
        foreach (var block in blocks)
        {
            AddBlock(block);
        }
    }

    private void AddBlock(BlockNode block)
    {
        switch (block)
        {
            case SectionNode section:
                _output.Append("<section>\n");
                if (!string.IsNullOrWhiteSpace(section.Title))
                {
                    AddLine("h2", [new TextRunNode(section.Title)]);
                }

                AddBlocks(section.Children);
                _output.Append("</section>\n");
                break;
            case HeadingNode heading:
                AddLine("h" + heading.Level.ToString(CultureInfo.InvariantCulture), heading.Inlines);
                break;
            case ParagraphNode paragraph:
                AddLine("p", paragraph.Inlines);
                break;
            case BlockQuoteNode quote:
                _output.Append("<blockquote>\n");
                AddBlocks(quote.Children);
                _output.Append("</blockquote>\n");
                break;
            case CodeBlockNode code:
                _output.Append("<pre><code");
                AddAttribute("class", string.IsNullOrWhiteSpace(code.Language) ? null : "language-" + code.Language);
                _output.Append('>').Append(Encode(code.Code)).Append("</code></pre>\n");
                break;
            case ThematicBreakNode:
                _output.Append("<hr />\n");
                break;
            case ListNode list:
                AddList(list);
                break;
            case TableNode table:
                AddTable(table);
                break;
            case UnknownNode unknown:
                _output.Append("<pre>").Append(Encode(unknown.RawText)).Append("</pre>\n");
                break;
        }
    }

    private void AddLine(string tag, IReadOnlyList<InlineNode> inlines)
    {
        _output.Append('<').Append(tag).Append('>');
        AddInlines(inlines);
        _output.Append("</").Append(tag).Append(">\n");
    }

    private void AddList(ListNode list)
    {
        var tag = list.IsOrdered ? "ol" : "ul";
        var isTight = DocumentContent.IsTight(list);
        _output.Append('<').Append(tag);
        AddAttribute("start", list.IsOrdered && list.StartNumber != 1 ? list.StartNumber.ToString(CultureInfo.InvariantCulture) : null);
        _output.Append(">\n");
        foreach (var item in list.Items)
        {
            _output.Append("<li>");
            if (item.IsChecked is { } isChecked)
            {
                _output.Append("<input type=\"checkbox\" disabled=\"\"").Append(isChecked ? " checked=\"\"" : string.Empty).Append(" /> ");
            }

            if ((isTight || item.IsChecked is not null) && item.Children is [ParagraphNode text, ..])
            {
                AddInlines(text.Inlines);
                AddBlocks([.. item.Children.Skip(1)]);
            }
            else
            {
                AddBlocks(item.Children);
            }

            _output.Append("</li>\n");
        }

        _output.Append("</").Append(tag).Append(">\n");
    }

    private void AddTable(TableNode table)
    {
        _output.Append("<table>\n");
        if (!string.IsNullOrWhiteSpace(table.Caption))
        {
            AddLine("caption", [new TextRunNode(table.Caption)]);
        }

        var headers = table.Rows.TakeWhile(static r => r.IsHeader || (r.Cells.Count > 0 && r.Cells.All(static c => c.IsHeader))).Count();
        AddRows("thead", table.Rows.Take(headers));
        AddRows("tbody", table.Rows.Skip(headers));
        _output.Append("</table>\n");
    }

    private void AddRows(string group, IEnumerable<TableRowNode> rows)
    {
        var isEmpty = true;
        foreach (var row in rows)
        {
            _output.Append(isEmpty ? $"<{group}>\n<tr>" : "<tr>");
            isEmpty = false;
            foreach (var cell in row.Cells)
            {
                AddCell(cell, cell.IsHeader || row.IsHeader ? "th" : "td");
            }

            _output.Append("</tr>\n");
        }

        _output.Append(isEmpty ? string.Empty : $"</{group}>\n");
    }

    private void AddCell(TableCellNode cell, string tag)
    {
        _output.Append('<').Append(tag);
        AddAttribute("colspan", cell.ColumnSpan > 1 ? cell.ColumnSpan.ToString(CultureInfo.InvariantCulture) : null);
        AddAttribute("rowspan", cell.RowSpan > 1 ? cell.RowSpan.ToString(CultureInfo.InvariantCulture) : null);
        _output.Append('>');
        if (cell.Blocks is [ParagraphNode text])
        {
            AddInlines(text.Inlines);
        }
        else
        {
            AddBlocks(cell.Blocks);
        }

        _output.Append("</").Append(tag).Append('>');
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
                    _output.Append(note is null ? Encode(piece) : Reference(note));
                }

                break;
            case EmphasisNode emphasis:
                AddWrapped("em", emphasis.Inlines);
                break;
            case StrongNode strong:
                AddWrapped("strong", strong.Inlines);
                break;
            case CodeSpanNode code:
                _output.Append("<code>").Append(Encode(code.Code)).Append("</code>");
                break;
            case LinkNode link:
                _output.Append("<a");
                AddAttribute("href", link.Target);
                AddAttribute("title", link.Title);
                _output.Append('>');
                AddInlines(link.Inlines);
                _output.Append("</a>");
                break;
            case ImageNode image:
                _output.Append("<img");
                AddAttribute("src", image.Source);
                _output.Append(" alt=\"").Append(Encode(image.AlternativeText ?? string.Empty)).Append('"');
                AddAttribute("title", image.Title);
                _output.Append(" />");
                break;
            case InlineMathNode math:
                _output.Append("<span class=\"math inline\">").Append(Encode(math.Expression)).Append("</span>");
                break;
            case LineBreakNode lineBreak:
                _output.Append(lineBreak.IsHard ? "<br />\n" : " ");
                break;
        }
    }

    private void AddWrapped(string tag, IReadOnlyList<InlineNode> inlines)
    {
        _output.Append('<').Append(tag).Append('>');
        AddInlines(inlines);
        _output.Append("</").Append(tag).Append('>');
    }

    private string Reference(DocumentNotes.Note note)
    {
        var id = _usedNotes.Add(note.Label) ? $" id=\"fnref{Id(note)}\"" : string.Empty;
        return $"<a href=\"#fn{Id(note)}\" class=\"footnote-ref\"{id} role=\"doc-noteref\"><sup>{note.Number.ToString(CultureInfo.InvariantCulture)}</sup></a>";
    }
}