using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Rtf;

/// <summary>What the properties of a paragraph say about its place in the document.</summary>
internal readonly record struct RtfParagraph(int HeadingLevel, bool IsQuote, bool IsCode, bool InTable, int Depth);

/// <summary>Collects the paragraphs, lists, and tables of one text: the document, a note, or a text box.</summary>
internal sealed class RtfStory
{
    private const int MaxMarkerLength = 8;

    private readonly Flow _body = new();
    private readonly List<List<BlockNode>> _cells = [];
    private readonly List<TableRowNode> _rows = [];
    private Flow _cell = new();
    private string _typed = string.Empty;
    private string? _marker;

    public StyledTextBuilder Text { get; private set; } = new();

    /// <summary>Gets the text boxes anchored in the current paragraph; they go after it.</summary>
    public List<BlockNode> Floating { get; } = [];

    public bool IsHeaderRow { get; set; }

    public void Add(string text, RunStyle style)
    {
        if (_typed.Length <= MaxMarkerLength)
        {
            _typed += text;
        }

        Text.Add(text, style);
    }

    public void SetMarker(string marker) => _marker = marker.Trim();

    /// <summary>Older writers type the bullet or number of an item, followed by a tab, as normal text.</summary>
    public bool TryTakeTypedMarker()
    {
        var typed = _typed.Trim();
        if (_marker is not null || typed.Length is 0 or > MaxMarkerLength || !(IsNumber(typed) || (typed.Length == 1 && !char.IsLetterOrDigit(typed[0]))))
        {
            return false;
        }

        _marker = typed;
        Text = new StyledTextBuilder();
        return true;
    }

    public void EndParagraph(RtfParagraph paragraph)
    {
        var inlines = Text.Build();
        TrimEdges(inlines);
        if (!paragraph.InTable)
        {
            FlushTable();
        }

        var flow = paragraph.InTable ? _cell : _body;
        if (inlines.Count > 0)
        {
            AddParagraph(flow, inlines, paragraph);
        }

        flow.Add(Floating);
        Floating.Clear();
        Text = new StyledTextBuilder();
        _typed = string.Empty;
        _marker = null;
    }

    public void EndCell()
    {
        _cells.Add(_cell.Finish());
        _cell = new Flow();
    }

    public void EndRow()
    {
        if (_cells.Count > 0)
        {
            var isHeader = IsHeaderRow;
            _rows.Add(new TableRowNode(_cells.Select(blocks => new TableCellNode(isHeader ? [.. blocks.Select(WithoutBold)] : blocks, isHeader)).ToArray(), isHeader));
        }

        _cells.Clear();
        IsHeaderRow = false;
    }

    public List<BlockNode> Finish()
    {
        EndParagraph(default);
        return _body.Finish();
    }

    private void FlushTable()
    {
        if (_cell.Finish() is { Count: > 0 } rest)
        {
            _cells.Add(rest);
            _cell = new Flow();
        }

        EndRow();
        if (_rows.Count > 0)
        {
            _body.Add([new TableNode(_rows.ToArray())]);
            _rows.Clear();
        }
    }

    private void AddParagraph(Flow flow, List<InlineNode> inlines, RtfParagraph paragraph)
    {
        if (paragraph.HeadingLevel > 0)
        {
            InlineNode[] number = _marker is not null && IsNumber(_marker) ? [new TextRunNode(_marker + " ")] : [];
            flow.Add([new HeadingNode(Math.Min(paragraph.HeadingLevel, 6), [.. number, .. WithoutBold(inlines)])]);
        }
        else if (!string.IsNullOrEmpty(_marker))
        {
            var isOrdered = IsNumber(_marker);
            flow.AddItem(paragraph.Depth, isOrdered, new ParagraphNode(inlines), isOrdered ? ReadNumber(_marker) : 1);
        }
        else if (paragraph.IsCode)
        {
            flow.AddCode(string.Concat(inlines.Select(CodeParagraph.PlainText)));
        }
        else if (CodeParagraph.TryCreate(inlines) is { } code)
        {
            flow.AddCode(code.Code);
        }
        else if (paragraph.IsQuote)
        {
            flow.AddQuote(new ParagraphNode(inlines));
        }
        else
        {
            flow.Add([new ParagraphNode(inlines)]);
        }
    }

    private static void TrimEdges(List<InlineNode> inlines)
    {
        while (inlines.Count > 0 && inlines[0] is TextRunNode first)
        {
            var text = first.Text.TrimStart();
            inlines[0] = new TextRunNode(text);
            if (text.Length > 0)
            {
                break;
            }

            inlines.RemoveAt(0);
        }

        if (inlines.Count > 0 && inlines[^1] is TextRunNode last)
        {
            inlines[^1] = new TextRunNode(last.Text.TrimEnd());
        }
    }

    /// <summary>Accepts "1.", "2)", "(3)", "1.2.", "a.", and "iv.".</summary>
    private static bool IsNumber(string marker)
    {
        var core = marker.Trim('(', ')', '.');
        return core.Length > 0 && core.Length < marker.Length &&
            (core.All(static c => char.IsAsciiDigit(c) || c == '.') || (core.Length == 1 && char.IsAsciiLetter(core[0])) ||
             core.All(static c => "ivxlcIVXLC".Contains(c, StringComparison.Ordinal)));
    }

    private static int ReadNumber(string marker)
    {
        var last = marker.Trim('(', ')', '.').Split('.')[^1];
        return int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;
    }

    /// <summary>Blocks in reading order, with the consecutive list items, code lines, and quotes joined.</summary>
    private sealed class Flow
    {
        private readonly List<BlockNode> _blocks = [];
        private readonly ListTreeBuilder _lists = new();

        public void Add(List<BlockNode> blocks)
        {
            if (blocks.Count > 0)
            {
                _lists.Flush(_blocks);
                _blocks.AddRange(blocks);
            }
        }

        public void AddItem(int depth, bool isOrdered, ParagraphNode paragraph, int number)
        {
            List<BlockNode> blocks = [paragraph];
            var isChecked = TaskMark.Take(blocks);
            _lists.Add(depth, isOrdered, blocks, isChecked, number);
        }

        public void AddCode(string code)
        {
            _lists.Flush(_blocks);
            if (_blocks is [.., CodeBlockNode previous])
            {
                _blocks[^1] = new CodeBlockNode(previous.Code + "\n" + code);
            }
            else
            {
                _blocks.Add(new CodeBlockNode(code));
            }
        }

        public void AddQuote(ParagraphNode paragraph)
        {
            _lists.Flush(_blocks);
            if (_blocks is [.., BlockQuoteNode previous])
            {
                _blocks[^1] = new BlockQuoteNode([.. previous.Children, paragraph]);
            }
            else
            {
                _blocks.Add(new BlockQuoteNode([paragraph]));
            }
        }

        public List<BlockNode> Finish()
        {
            _lists.Flush(_blocks);
            return _blocks;
        }
    }

    private static BlockNode WithoutBold(BlockNode block) => block is ParagraphNode paragraph ? new ParagraphNode([.. WithoutBold(paragraph.Inlines)]) : block;

    /// <summary>In RTF the style of the headings is written as bold in each one, so it is not part of the text.</summary>
    private static IEnumerable<InlineNode> WithoutBold(IReadOnlyList<InlineNode> inlines) =>
        inlines.All(static i => i is StrongNode || (i is TextRunNode text && string.IsNullOrWhiteSpace(text.Text)))
            ? inlines.SelectMany(static i => i is StrongNode strong ? strong.Inlines : [i])
            : inlines;
}