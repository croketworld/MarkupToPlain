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

namespace MarkupToPlain.Formats.Ooxml.Word;

/// <summary>Reads the content of a Word document. Elements are matched by local name to accept the strict variant too.</summary>
internal sealed class WordParser(
    ConversionOptions options,
    WordStyles styles,
    IReadOnlyDictionary<string, OoxmlRelationship> relationships,
    Func<bool, string, string>? labelNote = null)
{
    private readonly Stack<(StringBuilder Instruction, bool IsResult)> _fields = new();
    private List<BlockNode> _floating = [];
    private int _depth;

    public int HiddenRuns { get; private set; }

    public int DeletedRuns { get; private set; }

    public List<BlockNode> ReadBlocks(XElement container)
    {
        var state = new BlockState();
        if (++_depth <= options.MaxDepth)
        {
            foreach (var child in container.Elements())
            {
                ReadBlock(child, state);
            }
        }

        _depth--;
        state.Flush();
        return state.Output;
    }

    private void ReadBlock(XElement element, BlockState state)
    {
        switch (element.Name.LocalName)
        {
            case "p":
                ReadParagraph(element, state);
                break;
            case "tbl":
                state.Flush();
                AddTable(element, state.Output);
                break;
            case "sdt" or "sdtContent" or "ins" or "moveTo" or "customXml" or "smartTag" or "AlternateContent" or "Choice":
                foreach (var child in Contents(element))
                {
                    ReadBlock(child, state);
                }

                break;
        }
    }

    private static IEnumerable<XElement> Contents(XElement element)
    {
        if (element.Name.LocalName != "AlternateContent")
        {
            return element.Elements();
        }

        var chosen = element.Elements().FirstOrDefault(static e => e.Name.LocalName == "Choice" && e.HasElements) ?? element.Elements().FirstOrDefault();
        return chosen?.Elements() ?? [];
    }

    private void ReadParagraph(XElement paragraph, BlockState state)
    {
        var properties = WordStyles.Child(paragraph, "pPr");
        var heading = styles.HeadingLevel(properties);
        var kind = heading is null ? styles.Kind(properties) : WordParagraphKind.Normal;
        var outer = _floating;
        _floating = [];
        var builder = new StyledTextBuilder();
        ReadInlines(paragraph, builder, new RunContext(null, heading is not null || kind == WordParagraphKind.Code, kind == WordParagraphKind.Code));
        var inlines = builder.Build();
        var floating = _floating;
        _floating = outer;
        if (inlines.Any(static i => i is not (TextRunNode or LineBreakNode) || (i is TextRunNode text && !string.IsNullOrWhiteSpace(text.Text))))
        {
            AddParagraph(properties, heading, kind, inlines, state);
        }
        else if (kind == WordParagraphKind.Code && state.Code.Count > 0)
        {
            state.Code.Add(string.Empty);
        }

        if (floating.Count > 0)
        {
            state.Flush();
            state.Output.AddRange(floating);
        }
    }

    private void AddParagraph(XElement? properties, int? heading, WordParagraphKind kind, List<InlineNode> inlines, BlockState state)
    {
        if (heading is { } level)
        {
            state.Flush();
            state.Output.Add(new HeadingNode(level, inlines));
            return;
        }

        if (kind == WordParagraphKind.Code)
        {
            state.FlushLists();
            state.FlushQuote();
            state.Code.Add(string.Concat(inlines.Select(PlainText)));
            return;
        }

        var place = styles.ListPlace(properties);
        if (place is { } item)
        {
            AddListItem(item, inlines, state);
            return;
        }

        state.FlushLists();
        state.FlushCode();
        if (kind == WordParagraphKind.Quote)
        {
            state.Quote.Add(new ParagraphNode(inlines));
            return;
        }

        state.Flush();
        state.Output.Add(new ParagraphNode(inlines));
    }

    private static void AddListItem((int Level, bool Ordered, int Number, bool IsContinuation) item, List<InlineNode> inlines, BlockState state)
    {
        state.FlushCode();
        state.FlushQuote();
        if (item.IsContinuation)
        {
            if (state.Lists.HasItems)
            {
                state.Lists.AppendToLast([new ParagraphNode(inlines)]);
            }
            else
            {
                state.Output.Add(new ParagraphNode(inlines));
            }

            return;
        }

        bool? isChecked = null;
        if (inlines[0] is TextRunNode { Text: ['☐' or '☑' or '☒', ..] } first)
        {
            isChecked = first.Text[0] != '☐';
            inlines[0] = new TextRunNode(first.Text[1..].TrimStart());
        }

        state.Lists.Add(item.Level, item.Ordered, [new ParagraphNode(inlines)], isChecked, item.Number);
    }

    private static string PlainText(InlineNode inline) =>
        inline switch
        {
            TextRunNode text => text.Text,
            CodeSpanNode code => code.Code,
            LineBreakNode => "\n",
            _ => string.Concat(inline.EnumerateChildren().OfType<InlineNode>().Select(PlainText))
        };

    private void ReadInlines(XElement container, StyledTextBuilder output, RunContext context)
    {
        foreach (var child in Contents(container))
        {
            ReadInline(child, output, context);
        }
    }

    private void ReadInline(XElement element, StyledTextBuilder output, RunContext context)
    {
        switch (element.Name.LocalName)
        {
            case "r":
                ReadRun(element, output, context);
                break;
            case "hyperlink":
                ReadInlines(element, output, context with { Link = ResolveLink(element) ?? context.Link });
                break;
            case "fldSimple":
                ReadInlines(element, output, context with { Link = FieldLink(WordStyles.Value(element, "instr") ?? string.Empty) ?? context.Link });
                break;
            case "oMath":
                output.Add(new InlineMathNode(OfficeMath.Linearize(element).Trim()));
                break;
            case "del" or "moveFrom":
                DeletedRuns++;
                break;
            case "ins" or "moveTo" or "smartTag" or "sdt" or "sdtContent" or "customXml" or "oMathPara" or "AlternateContent" or "Choice" or "dir" or "bdo":
                ReadInlines(element, output, context);
                break;
        }
    }

    private string? ResolveLink(XElement hyperlink) =>
        WordStyles.Value(hyperlink, "id") is { } id && relationships.TryGetValue(id, out var relationship) ? relationship.Target
            : WordStyles.Value(hyperlink, "anchor") is { } anchor ? "#" + anchor : null;

    private static string? FieldLink(string instruction)
    {
        var parts = instruction.Trim().Split('"');
        return parts.Length > 1 && parts[0].Trim().Equals("HYPERLINK", StringComparison.OrdinalIgnoreCase) ? parts[1] : null;
    }

    private void ReadRun(XElement run, StyledTextBuilder output, RunContext context)
    {
        var properties = WordStyles.Child(run, "rPr");
        if (WordStyles.Flag(properties, "vanish") == true && !options.IncludeHiddenContent)
        {
            HiddenRuns++;
            return;
        }

        var link = context.Link ?? _fields.Where(static f => f.IsResult).Select(static f => FieldLink(f.Instruction.ToString())).FirstOrDefault(static l => l is not null);
        var style = new RunStyle(
            !context.IgnoreStyle && styles.IsOn(properties, "b"),
            !context.IgnoreStyle && styles.IsOn(properties, "i"),
            !context.IsCode && styles.IsCode(properties),
            link);
        var script = WordStyles.Value(WordStyles.Child(properties, "vertAlign"));
        foreach (var child in Contents(run))
        {
            ReadRunChild(child, output, style, script, context);
        }
    }

    private void ReadRunChild(XElement child, StyledTextBuilder output, RunStyle style, string? script, RunContext context)
    {
        if (ReadField(child) || _fields.Any(static f => !f.IsResult))
        {
            return;
        }

        switch (child.Name.LocalName)
        {
            case "t":
                output.Add(script is "superscript" or "subscript" ? ScriptText.Convert(child.Value, script == "superscript") : child.Value, style);
                break;
            case "tab" or "ptab":
                output.Add(context.IsCode ? "\t" : " ", style);
                break;
            case "br" when WordStyles.Value(child, "type") is null or "textWrapping":
            case "cr":
                output.Add(new LineBreakNode(isHard: true), style);
                break;
            case "noBreakHyphen":
                output.Add("-", style);
                break;
            case "sym":
                AddSymbol(child, output, style);
                break;
            case "footnoteReference" or "endnoteReference" when labelNote is not null && WordStyles.Value(child, "id") is { } id:
                output.Add(NoteReference.Create(labelNote(child.Name.LocalName == "endnoteReference", id)));
                break;
            case "drawing" or "pict" or "object" or "AlternateContent":
                ReadDrawing(child, output);
                break;
        }
    }

    private bool ReadField(XElement child)
    {
        switch (child.Name.LocalName)
        {
            case "fldChar":
                UpdateField(WordStyles.Value(child, "fldCharType"));
                return true;
            case "instrText":
                if (_fields.TryPeek(out var field))
                {
                    field.Instruction.Append(child.Value);
                }

                return true;
            default:
                return false;
        }
    }

    private void UpdateField(string? type)
    {
        if (type == "begin")
        {
            _fields.Push((new StringBuilder(), false));
        }
        else if (_fields.TryPop(out var field) && type == "separate")
        {
            _fields.Push((field.Instruction, true));
        }
    }

    private static void AddSymbol(XElement symbol, StyledTextBuilder output, RunStyle style)
    {
        if (int.TryParse(WordStyles.Value(symbol, "char"), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
        {
            // Symbol fonts keep their characters in a private area; only the plain ones have a safe equivalent.
            var isPrivate = code is >= 0xE000 and <= 0xF8FF;
            output.Add(isPrivate ? "•" : ((char)code).ToString(), style);
        }
    }

    private void ReadDrawing(XElement drawing, StyledTextBuilder output)
    {
        foreach (var box in drawing.Descendants().Where(static e => e.Name.LocalName == "txbxContent" && !e.Ancestors().Any(static a => a.Name.LocalName == "Fallback")))
        {
            _floating.AddRange(ReadBlocks(box));
        }

        var picture = drawing.Descendants().FirstOrDefault(static e => e.Name.LocalName is "docPr");
        var alternative = WordStyles.Value(picture, "descr") ??
            WordStyles.Value(drawing.Descendants().FirstOrDefault(static e => e.Name.LocalName == "shape"), "alt");
        var embedded = drawing.Descendants().FirstOrDefault(static e => e.Name.LocalName is "blip" or "imagedata");
        if (embedded is null)
        {
            return;
        }

        var id = WordStyles.Value(embedded, "embed") ?? WordStyles.Value(embedded, "link") ?? WordStyles.Value(embedded, "id");
        var source = id is not null && relationships.TryGetValue(id, out var relationship) ? relationship.Target : "image";
        output.Add(new ImageNode(source, string.IsNullOrWhiteSpace(alternative) ? null : alternative.Trim()));
    }

    private void AddTable(XElement table, List<BlockNode> output)
    {
        var look = WordStyles.Child(WordStyles.Child(table, "tblPr"), "tblLook");
        var marksFirstRow = WordStyles.Value(look, "firstRow") == "1" && WordStyles.Child(WordStyles.Child(table, "tblPr"), "tblStyle") is not null;
        var rows = new List<TableRowNode>();
        foreach (var row in Unwrap(table, "tr"))
        {
            var properties = WordStyles.Child(row, "trPr");
            if (WordStyles.Child(properties, "del") is not null)
            {
                continue;
            }

            var isHeader = WordStyles.Flag(properties, "tblHeader") == true || (marksFirstRow && rows.Count == 0);
            var cells = Unwrap(row, "tc").Select(cell => ReadCell(cell, isHeader)).ToArray();
            if (cells.Length > 0)
            {
                rows.Add(new TableRowNode(cells, isHeader));
            }
        }

        if (rows.Count > 0)
        {
            output.Add(new TableNode(rows));
        }
    }

    private TableCellNode ReadCell(XElement cell, bool isHeader)
    {
        var properties = WordStyles.Child(cell, "tcPr");
        var span = int.TryParse(WordStyles.Value(WordStyles.Child(properties, "gridSpan")), NumberStyles.None, CultureInfo.InvariantCulture, out var columns) ? columns : 1;
        var isCovered = WordStyles.Child(properties, "vMerge") is { } merge && WordStyles.Value(merge) != "restart";
        return new TableCellNode(isCovered ? [] : ReadBlocks(cell), isHeader, Math.Max(1, span));
    }

    private static IEnumerable<XElement> Unwrap(XElement parent, string name) =>
        parent.Elements().SelectMany(e => e.Name.LocalName == name ? [e]
            : e.Name.LocalName is "sdt" or "sdtContent" or "ins" or "customXml" ? Unwrap(e, name) : Enumerable.Empty<XElement>());

    private sealed record RunContext(string? Link, bool IgnoreStyle, bool IsCode);

    /// <summary>Paragraphs that belong together (lists, quotes, code) until something else comes.</summary>
    private sealed class BlockState
    {
        public List<BlockNode> Output { get; } = [];

        public ListTreeBuilder Lists { get; } = new();

        public List<BlockNode> Quote { get; } = [];

        public List<string> Code { get; } = [];

        public void Flush()
        {
            FlushLists();
            FlushQuote();
            FlushCode();
        }

        public void FlushLists() => Lists.Flush(Output);

        public void FlushQuote()
        {
            if (Quote.Count > 0)
            {
                Output.Add(new BlockQuoteNode([.. Quote]));
                Quote.Clear();
            }
        }

        public void FlushCode()
        {
            if (Code.Count > 0)
            {
                Output.Add(new CodeBlockNode(string.Join('\n', Code).TrimEnd('\n')));
                Code.Clear();
            }
        }
    }
}