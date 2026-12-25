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
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.OpenDocument;

/// <summary>Reads the text content shared by the OpenDocument formats.</summary>
internal sealed class OpenDocumentParser(ConversionOptions options, OpenDocumentStyles styles, IReadOnlyDictionary<string, string> formulas)
{
    private const int MaxRepeatedRows = 256;

    private readonly Dictionary<string, int> _lastNumbers = new(StringComparer.Ordinal);
    private readonly HashSet<string> _noteLabels = new(StringComparer.Ordinal);
    private List<BlockNode> _floating = [];
    private int _depth;

    public List<FootnoteNode> Footnotes { get; } = [];

    public List<EndnoteNode> Endnotes { get; } = [];

    public OpenDocumentStyles Styles => styles;

    public List<BlockNode> ReadBlocks(XElement container)
    {
        var output = new List<BlockNode>();
        if (++_depth <= options.MaxDepth)
        {
            var group = new ParagraphGroup(output);
            foreach (var child in container.Elements())
            {
                ReadBlock(child, output, group);
            }

            group.Flush();
        }

        _depth--;
        return output;
    }

    private void ReadBlock(XElement element, List<BlockNode> output, ParagraphGroup group)
    {
        var name = element.Name.LocalName;
        if (name == "p")
        {
            ReadParagraph(element, output, group);
            return;
        }

        group.Flush();
        switch (name)
        {
            case "h":
                AddHeading(element, output);
                break;
            case "list":
                output.AddRange(ReadList(element, null, 1));
                break;
            case "table":
                AddTable(element, output);
                break;
            case "frame":
                ReadFrame(element, output);
                break;
            case "tracked-changes" or "notes" or "forms" or "annotation" or "sequence-decls" or "variable-decls" or "user-field-decls" or "soft-page-break" or "title" or "desc":
                break;
            default:
                // Sections, indexes, groups, and shapes only wrap other blocks.
                output.AddRange(ReadBlocks(element));
                break;
        }
    }

    private void AddHeading(XElement element, List<BlockNode> output)
    {
        var inlines = ReadInlines(element, plain: true, out var floating);
        if (inlines.Count > 0)
        {
            var level = int.TryParse(OpenDocumentStyles.Value(element, "outline-level"), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 1;
            output.Add(new HeadingNode(Math.Clamp(level, 1, 6), inlines));
        }

        output.AddRange(floating);
    }

    private void ReadParagraph(XElement element, List<BlockNode> output, ParagraphGroup group)
    {
        var style = OpenDocumentStyles.Value(element, "style-name");
        var isTitle = styles.IsParagraph(style, "Title");
        var isCode = styles.IsParagraph(style, "Preformatted_20_Text", "Preformatted_Text", "Source_20_Code", "Source_Code");
        var inlines = ReadInlines(element, isTitle || isCode, out var floating);
        if (isCode)
        {
            group.Code.Add(string.Concat(inlines.Select(PlainText)));
        }
        else if (inlines.Count == 0)
        {
            group.Flush();
        }
        else if (isTitle)
        {
            group.Flush();
            output.Add(new HeadingNode(1, inlines));
        }
        else if (styles.IsParagraph(style, "Quotations"))
        {
            group.Quote.Add(new ParagraphNode(inlines));
        }
        else
        {
            group.Flush();
            output.Add(new ParagraphNode(inlines));
        }

        if (floating.Count > 0)
        {
            group.Flush();
            output.AddRange(floating);
        }
    }

    private static string PlainText(InlineNode inline) =>
        inline switch
        {
            TextRunNode text => text.Text,
            CodeSpanNode code => code.Code,
            LineBreakNode => "\n",
            _ => string.Concat(inline.EnumerateChildren().OfType<InlineNode>().Select(PlainText))
        };

    private List<BlockNode> ReadList(XElement list, string? inheritedStyle, int level)
    {
        var style = OpenDocumentStyles.Value(list, "style-name") ?? inheritedStyle;
        var (ordered, start) = styles.ListLevel(style, level);
        var counter = string.Create(CultureInfo.InvariantCulture, $"{style}:{level}");
        var continues = OpenDocumentStyles.Value(list, "continue-numbering") == "true" || OpenDocumentStyles.Value(list, "continue-list") is not null;
        var number = continues && _lastNumbers.TryGetValue(counter, out var last) ? last + 1 : start;
        var items = new List<ListItemNode>();
        var loose = new List<BlockNode>();
        foreach (var item in list.Elements().Where(static e => e.Name.LocalName is "list-item" or "list-header"))
        {
            var blocks = ReadItem(item, style, level);
            if (items.Count == 0 && int.TryParse(OpenDocumentStyles.Value(item, "start-value"), NumberStyles.None, CultureInfo.InvariantCulture, out var explicitStart))
            {
                number = explicitStart;
            }

            if (ordered is null || blocks.Exists(static b => b is HeadingNode))
            {
                loose.AddRange(blocks);
            }
            else if (blocks is [ListNode, ..])
            {
                // An item with only a deeper list inside belongs to the item before it.
                AddDeeperList(blocks, items, loose);
            }
            else if (blocks.Count > 0)
            {
                items.Add(CreateItem(blocks));
            }
        }

        _lastNumbers[counter] = number + items.Count - 1;
        return items.Count == 0 ? loose : [.. loose, new ListNode(ordered == true, items, number)];
    }

    private List<BlockNode> ReadItem(XElement item, string? style, int level)
    {
        var blocks = new List<BlockNode>();
        if (++_depth <= options.MaxDepth)
        {
            var group = new ParagraphGroup(blocks);
            foreach (var child in item.Elements())
            {
                if (child.Name.LocalName == "list")
                {
                    group.Flush();
                    blocks.AddRange(ReadList(child, style, level + 1));
                }
                else
                {
                    ReadBlock(child, blocks, group);
                }
            }

            group.Flush();
        }

        _depth--;
        return blocks;
    }

    private static void AddDeeperList(List<BlockNode> blocks, List<ListItemNode> items, List<BlockNode> loose)
    {
        if (items.Count == 0)
        {
            loose.AddRange(blocks);
            return;
        }

        var previous = items[^1];
        items[^1] = new ListItemNode([.. previous.Children, .. blocks], previous.IsChecked);
    }

    private static ListItemNode CreateItem(List<BlockNode> blocks)
    {
        var isChecked = TaskMark.Take(blocks);
        return new ListItemNode(blocks, isChecked);
    }
    private void AddTable(XElement table, List<BlockNode> output)
    {
        var rows = new List<TableRowNode>();
        foreach (var row in Rows(table))
        {
            var isHeader = row.Parent?.Name.LocalName == "table-header-rows";
            var cells = new List<TableCellNode>();
            var covered = 0;
            foreach (var cell in row.Elements().Where(static e => e.Name.LocalName is "table-cell" or "covered-table-cell"))
            {
                if (covered > 0 && cell.Name.LocalName == "covered-table-cell")
                {
                    covered -= Repeated(cell, "number-columns-repeated");
                    continue;
                }

                var blocks = cell.Name.LocalName == "table-cell" ? ReadBlocks(cell) : [];
                var span = int.TryParse(OpenDocumentStyles.Value(cell, "number-columns-spanned"), NumberStyles.None, CultureInfo.InvariantCulture, out var columns) ? columns : 1;
                covered = Math.Max(1, span) - 1;
                var node = new TableCellNode(blocks, isHeader, Math.Max(1, span));
                cells.AddRange(Enumerable.Repeat(node, blocks.Count == 0 ? Repeated(cell, "number-columns-repeated") : 1));
            }

            rows.AddRange(Enumerable.Repeat(new TableRowNode(cells, isHeader), Repeated(row, "number-rows-repeated")));
        }

        if (rows.Count > 0)
        {
            output.Add(new TableNode(rows));
        }
    }

    public static IEnumerable<XElement> Rows(XElement table) =>
        table.Elements().SelectMany(static e => e.Name.LocalName == "table-row" ? [e]
            : e.Name.LocalName is "table-header-rows" or "table-rows" or "table-row-group" ? Rows(e) : Enumerable.Empty<XElement>());

    private static int Repeated(XElement element, string attribute) =>
        int.TryParse(OpenDocumentStyles.Value(element, attribute), NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? Math.Clamp(count, 1, MaxRepeatedRows) : 1;

    private void ReadFrame(XElement frame, List<BlockNode> output)
    {
        var kind = OpenDocumentStyles.Value(frame, "class");
        if (kind is "page-number" or "date-time" or "footer" or "header")
        {
            return;
        }

        foreach (var child in frame.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "text-box" when kind == "title":
                    AddSlideTitle(child, output);
                    break;
                case "text-box":
                    output.AddRange(ReadBlocks(child));
                    break;
                case "table":
                    AddTable(child, output);
                    return;
                case "image" or "object" when CreateObject(frame, child) is { } node:
                    output.Add(new ParagraphNode([node]));
                    return;
            }
        }
    }

    private void AddSlideTitle(XElement box, List<BlockNode> output)
    {
        var inlines = new List<InlineNode>();
        foreach (var block in ReadBlocks(box).OfType<ParagraphNode>())
        {
            if (inlines.Count > 0)
            {
                inlines.Add(new TextRunNode(" "));
            }

            inlines.AddRange(block.Inlines.Select(static i => i is LineBreakNode ? new TextRunNode(" ") : i));
        }

        if (inlines.Count > 0)
        {
            output.Add(new HeadingNode(1, inlines));
        }
    }

    /// <summary>Creates the node of a picture with a description, or of a formula. Other objects give nothing.</summary>
    private InlineNode? CreateObject(XElement frame, XElement content)
    {
        var target = OpenDocumentStyles.Value(content, "href") ?? "image";
        if (content.Name.LocalName == "object")
        {
            return formulas.TryGetValue(target, out var formula) && formula.Length > 0 ? new InlineMathNode(formula) : null;
        }

        var description = frame.Elements().FirstOrDefault(static e => e.Name.LocalName == "desc")?.Value ??
            frame.Elements().FirstOrDefault(static e => e.Name.LocalName == "title")?.Value;
        return string.IsNullOrWhiteSpace(description) && frame.Elements().Any(static e => e.Name.LocalName == "object")
            ? null
            : new ImageNode(target, string.IsNullOrWhiteSpace(description) ? null : description.Trim());
    }

    /// <summary>Reads the running text of a paragraph and, apart, the text boxes anchored in it.</summary>
    public List<InlineNode> ReadInlines(XElement paragraph, bool plain, out List<BlockNode> floating)
    {
        var outer = _floating;
        _floating = [];
        var builder = new StyledTextBuilder();
        var state = new TextState();
        ReadInlines(paragraph, builder, new InlineContext(default, plain, 0), state);
        floating = _floating;
        _floating = outer;
        var inlines = builder.Build();
        if (!plain && inlines.Count > 0 && inlines[^1] is TextRunNode last)
        {
            inlines[^1] = new TextRunNode(last.Text.TrimEnd(' '));
        }

        return inlines.All(static i => i is TextRunNode text && string.IsNullOrWhiteSpace(text.Text)) ? [] : inlines;
    }

    private void ReadInlines(XElement container, StyledTextBuilder output, InlineContext context, TextState state)
    {
        foreach (var node in container.Nodes())
        {
            if (node is XText text)
            {
                var collapsed = state.Collapse(text.Value);
                output.Add(context.Script == 0 ? collapsed : ScriptText.Convert(collapsed, context.Script > 0), context.Style);
            }
            else if (node is XElement element)
            {
                ReadInline(element, output, context, state);
            }
        }
    }

    private void ReadInline(XElement element, StyledTextBuilder output, InlineContext context, TextState state)
    {
        switch (element.Name.LocalName)
        {
            case "s":
                var count = int.TryParse(OpenDocumentStyles.Value(element, "c"), NumberStyles.None, CultureInfo.InvariantCulture, out var spaces) ? Math.Clamp(spaces, 1, 1000) : 1;
                output.Add(new string(' ', count), context.Style);
                break;
            case "tab":
                output.Add(context.Plain ? "\t" : " ", context.Style);
                break;
            case "line-break":
                output.Add(new LineBreakNode(isHard: true));
                state.AfterSpace = false;
                break;
            case "span":
                ReadSpan(element, output, context, state);
                break;
            case "a":
                ReadInlines(element, output, context with { Style = context.Style with { Link = OpenDocumentStyles.Value(element, "href") } }, state);
                break;
            case "note":
                output.Add(ReadNote(element));
                state.AfterSpace = false;
                break;
            case "frame":
                ReadInlineFrame(element, output);
                break;
            case "annotation" or "annotation-end" or "ruby-text" or "bookmark" or "bookmark-start" or "bookmark-end" or "change" or "change-start" or "change-end" or "title" or "desc":
                break;
            case "custom-shape" or "rect" or "ellipse" or "g" or "line":
                _floating.AddRange(ReadBlocks(element));
                break;
            default:
                // Fields (dates, page numbers, references) carry the text they showed when the file was saved.
                ReadInlines(element, output, context, state);
                break;
        }
    }

    private void ReadSpan(XElement span, StyledTextBuilder output, InlineContext context, TextState state)
    {
        var name = OpenDocumentStyles.Value(span, "style-name");
        if (styles.IsHidden(name) && !options.IncludeHiddenContent)
        {
            return;
        }

        var script = styles.Script(name);
        ReadInlines(span, output, context with { Style = context.Plain ? context.Style : styles.Apply(context.Style, name), Script = script == 0 ? context.Script : script }, state);
    }

    private void ReadInlineFrame(XElement frame, StyledTextBuilder output)
    {
        foreach (var child in frame.Elements())
        {
            if (child.Name.LocalName == "text-box")
            {
                _floating.AddRange(ReadBlocks(child));
                return;
            }

            if (child.Name.LocalName is "image" or "object" && CreateObject(frame, child) is { } node)
            {
                output.Add(node);
                return;
            }
        }
    }

    private TextRunNode ReadNote(XElement note)
    {
        var isEndnote = OpenDocumentStyles.Value(note, "note-class") == "endnote";
        var citation = note.Elements().FirstOrDefault(static e => e.Name.LocalName == "note-citation")?.Value.Trim();
        var label = string.IsNullOrEmpty(citation) ? (_noteLabels.Count + 1).ToString(CultureInfo.InvariantCulture) : citation;
        while (!_noteLabels.Add(label))
        {
            label = "e" + label;
        }

        var body = note.Elements().FirstOrDefault(static e => e.Name.LocalName == "note-body");
        var blocks = body is null ? [] : ReadBlocks(body);
        if (isEndnote)
        {
            Endnotes.Add(new EndnoteNode(label, blocks));
        }
        else
        {
            Footnotes.Add(new FootnoteNode(label, blocks));
        }

        return NoteReference.Create(label);
    }

    private readonly record struct InlineContext(RunStyle Style, bool Plain, int Script);

    /// <summary>In these files a run of spaces and line ends counts as one space, even across elements.</summary>
    private sealed class TextState
    {
        public bool AfterSpace { get; set; } = true;

        public string Collapse(string text)
        {
            var output = new StringBuilder(text.Length);
            foreach (var character in text)
            {
                var isSpace = character is ' ' or '\t' or '\r' or '\n';
                if (!isSpace || !AfterSpace)
                {
                    output.Append(isSpace ? ' ' : character);
                }

                AfterSpace = isSpace;
            }

            return output.ToString();
        }
    }

    /// <summary>Quotes and code are written as consecutive paragraphs with the same style.</summary>
    private sealed class ParagraphGroup(List<BlockNode> output)
    {
        public List<BlockNode> Quote { get; } = [];

        public List<string> Code { get; } = [];

        public void Flush()
        {
            if (Quote.Count > 0)
            {
                output.Add(new BlockQuoteNode([.. Quote]));
                Quote.Clear();
            }

            if (Code.Exists(static l => !string.IsNullOrWhiteSpace(l)))
            {
                output.Add(new CodeBlockNode(string.Join('\n', Code).TrimEnd()));
            }

            Code.Clear();
        }
    }
}