using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.BBCode;

/// <summary>Reads nested BBCode tags.</summary>
internal sealed partial class BbCodeParser
{
    private readonly ConversionOptions _options;
    private readonly string _text;
    private int _position;
    private int _depth;

    private BbCodeParser(string text, ConversionOptions options)
    {
        _text = text;
        _options = options;
    }

    public static List<BlockNode> Parse(string text, ConversionOptions options)
    {
        var flow = new FlowBuilder();
        var parser = new BbCodeParser(text, options);
        while (parser._position < text.Length)
        {
            // A closing tag without its opening one ends the reading early: it is skipped and the reading goes on.
            parser.Read(flow, static _ => true);
        }

        return flow.Finish();
    }

    /// <summary>Reads content until one of the given closing tags, which is consumed and returned.</summary>
    private string? Read(FlowBuilder flow, Func<string, bool> isEnd)
    {
        while (_position < _text.Length)
        {
            var match = TagPattern().Match(_text, _position);
            var end = match.Success ? match.Index : _text.Length;
            AppendText(_text[_position..end], flow);
            _position = end;
            if (!match.Success)
            {
                return null;
            }

            var name = match.Groups["name"].Value.ToUpperInvariant();
            if (isEnd(name) && (name[0] is '/' or '*' || name is "TR" or "TD" or "TH"))
            {
                _position += match.Length;
                return name;
            }

            _position += match.Length;
            if (name[0] != '/')
            {
                ReadTag(name, match.Groups["value"].Value.Trim('"', '\'', ' '), flow);
            }
        }

        return null;
    }

    private static void AppendText(string text, FlowBuilder flow)
    {
        var paragraphs = ParagraphPattern().Split(text);
        for (var p = 0; p < paragraphs.Length; p++)
        {
            if (p > 0)
            {
                flow.FlushParagraph();
            }

            var lines = paragraphs[p].Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    flow.Append(new LineBreakNode(isHard: true));
                }

                flow.Append(lines[i]);
            }
        }
    }

    private void ReadTag(string name, string value, FlowBuilder flow)
    {
        switch (name)
        {
            case "CODE" or "PRE":
                ReadCode(name, value, flow);
                break;
            case "ICODE" or "TT":
                flow.Append(new CodeSpanNode(ReadRaw(name)));
                break;
            case "NOPARSE" or "PLAIN":
                AppendText(ReadRaw(name), flow);
                break;
            case "IMG":
                flow.Append(new ImageNode(ReadRaw(name).Trim(), AlternativePattern().Match(value) is { Success: true } alt ? alt.Groups["alt"].Value : null));
                break;
            case "HR":
                flow.AddBlock(new ThematicBreakNode());
                break;
            case "BR":
                flow.Append(new LineBreakNode(isHard: true));
                break;
            case "LIST" or "UL" or "OL":
                ReadList(name, value, flow);
                break;
            case "TABLE":
                ReadTable(flow);
                break;
            default:
                ReadContentTag(name, value, flow);
                break;
        }
    }

    private void ReadContentTag(string name, string value, FlowBuilder flow)
    {
        if (++_depth > _options.MaxDepth)
        {
            _depth--;
            return;
        }

        var inner = new FlowBuilder();
        switch (name)
        {
            case "B" or "STRONG":
                Read(inner, static end => end is "/B" or "/STRONG");
                AppendWrapped(flow, inner, static inlines => new StrongNode(inlines));
                break;
            case "I" or "EM":
                Read(inner, static end => end is "/I" or "/EM");
                AppendWrapped(flow, inner, static inlines => new EmphasisNode(inlines));
                break;
            case "URL" or "EMAIL":
                Read(inner, end => end == "/" + name);
                AppendLink(name, value, inner, flow);
                break;
            case "QUOTE":
                Read(inner, static end => end == "/QUOTE");
                AddQuote(value, inner, flow);
                break;
            case "H1" or "H2" or "H3" or "H4" or "H5" or "H6":
                Read(inner, end => end == "/" + name);
                flow.AddBlock(new HeadingNode(name[1] - '0', inner.FinishInline()));
                break;
            case "HEADING":
                Read(inner, static end => end == "/HEADING");
                flow.AddBlock(new HeadingNode(value is [>= '1' and <= '6'] ? value[0] - '0' : 1, inner.FinishInline()));
                break;
        }

        _depth--;
    }

    private static void AppendWrapped(FlowBuilder flow, FlowBuilder inner, Func<List<InlineNode>, InlineNode> wrap)
    {
        var blocks = inner.Finish();
        if (blocks is [ParagraphNode only])
        {
            flow.Append(wrap([.. only.Inlines]));
            return;
        }

        foreach (var block in blocks)
        {
            flow.AddBlock(block is ParagraphNode paragraph ? new ParagraphNode([wrap([.. paragraph.Inlines])]) : block);
        }
    }

    private static void AppendLink(string name, string value, FlowBuilder inner, FlowBuilder flow)
    {
        var label = inner.FinishInline();
        var target = value.Length > 0 ? value : string.Concat(label.OfType<TextRunNode>().Select(static t => t.Text)).Trim();
        if (name == "EMAIL")
        {
            flow.Append(new LinkNode("mailto:" + target, label));
            return;
        }

        flow.Append(new LinkNode(target, label));
    }

    private static void AddQuote(string value, FlowBuilder inner, FlowBuilder flow)
    {
        var blocks = inner.Finish();
        var author = QuoteDetailsPattern().Replace(value, string.Empty).Trim('"', '\'', ' ', ',');
        if (author.Length > 0)
        {
            blocks.Insert(0, new ParagraphNode([new StrongNode([new TextRunNode(author + ":")])]));
        }

        flow.AddBlock(new BlockQuoteNode(blocks));
    }

    private string ReadRaw(string name)
    {
        var close = string.Concat("[/", name, "]");
        var end = _text.IndexOf(close, _position, StringComparison.OrdinalIgnoreCase);
        var content = _text[_position..(end < 0 ? _text.Length : end)];
        _position = end < 0 ? _text.Length : end + close.Length;
        return content;
    }

    private void ReadCode(string name, string value, FlowBuilder flow)
    {
        var startsLine = _position < _text.Length && _text[_position] == '\n';
        var code = ReadRaw(name);
        if (!startsLine && !code.Contains('\n', StringComparison.Ordinal) && !IsAloneInLine(code, name))
        {
            flow.Append(new CodeSpanNode(code));
            return;
        }

        flow.AddBlock(new CodeBlockNode(code.Trim('\n'), value.Length > 0 ? value : null));
    }

    private bool IsAloneInLine(string code, string name)
    {
        var closing = _position - code.Length - name.Length - 3;
        var opening = _text.LastIndexOf('[', Math.Max(0, closing - 1), StringComparison.Ordinal);
        var lineStart = opening <= 0 ? 0 : _text.LastIndexOf('\n', opening - 1, StringComparison.Ordinal) + 1;
        var lineEnd = _text.IndexOf('\n', _position, StringComparison.Ordinal);
        return opening >= 0 && string.IsNullOrWhiteSpace(_text[lineStart..opening]) &&
            string.IsNullOrWhiteSpace(_text[_position..(lineEnd < 0 ? _text.Length : lineEnd)]);
    }

    private void ReadList(string name, string value, FlowBuilder flow)
    {
        var ordered = name == "OL" || value.Length > 0;
        var start = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;
        var items = new List<ListItemNode>();
        if (++_depth <= _options.MaxDepth)
        {
            var close = "/" + name;
            string? end;
            do
            {
                var item = new FlowBuilder();
                end = Read(item, tag => tag is "*" or "/LI" or "/*" || tag == close);
                var blocks = item.Finish();
                if (blocks.Count > 0)
                {
                    items.Add(new ListItemNode(blocks));
                }
            }
            while (end is not null && end != close);
        }

        _depth--;
        if (items.Count > 0)
        {
            flow.AddBlock(new ListNode(ordered, items, start));
        }
    }

    private void ReadTable(FlowBuilder flow)
    {
        var rows = new List<List<TableCellNode>>();
        var isHeader = false;
        string? end;
        do
        {
            var cell = new FlowBuilder();
            end = Read(cell, static tag => tag is "TR" or "/TR" or "TD" or "/TD" or "TH" or "/TH" or "/TABLE");
            switch (end)
            {
                case "TR":
                    rows.Add([]);
                    break;
                case "/TD" or "/TH" when rows.Count > 0:
                    rows[^1].Add(new TableCellNode(cell.Finish(), isHeader));
                    break;
                default:
                    isHeader = end == "TH";
                    break;
            }
        }
        while (end is not (null or "/TABLE"));

        var filled = rows.Where(static r => r.Count > 0).Select(static r => new TableRowNode(r, r.All(static c => c.IsHeader))).ToArray();
        if (filled.Length > 0)
        {
            flow.AddBlock(new TableNode(filled));
        }
    }

    [GeneratedRegex(
        @"\[(?<name>\*|/?(?:\*|b|i|u|s|em|strong|strike|del|ins|url|email|img|code|icode|pre|tt|noparse|plain|quote|list|ul|ol|li|table|thead|tbody|tr|td|th|color|colour|size|font|center|left|right|justify|align|indent|sub|sup|spoiler|highlight|hr|br|h[1-6]|heading|youtube|video|media|attach|user|mention))(?:[= ](?<value>[^\]\n]*))?\]",
        RegexOptions.IgnoreCase)]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"\n[ \t]*\n\s*")]
    private static partial Regex ParagraphPattern();

    [GeneratedRegex(@"alt=""?(?<alt>[^""\]]+)")]
    private static partial Regex AlternativePattern();

    [GeneratedRegex(@"[,;]\s*(?:post|member|date|topic|url)\s*[:=].*$|^(?:author|name)=", RegexOptions.IgnoreCase)]
    private static partial Regex QuoteDetailsPattern();
}