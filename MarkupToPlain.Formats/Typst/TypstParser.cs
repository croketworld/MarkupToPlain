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
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Typst;

/// <summary>Reads the text and structure of a Typst document without evaluating its code.</summary>
internal sealed partial class TypstParser
{
    private readonly LineMarkupContext _context;
    private readonly TextScanner _in;
    private readonly FlowBuilder _out = new();
    private bool _atLineStart = true;

    private TypstParser(LineMarkupContext context, string text)
    {
        _context = context;
        _in = new TextScanner(text);
    }

    public static List<BlockNode> ParseDocument(LineMarkupContext context, string text) => new TypstParser(context, text).Run().Finish();

    private FlowBuilder Nested(string text)
    {
        if (!_context.CanNest)
        {
            var flat = new FlowBuilder();
            flat.Append(text);
            return flat;
        }

        _context.Depth++;
        var flow = new TypstParser(_context, text).Run();
        _context.Depth--;
        return flow;
    }

    private FlowBuilder Run()
    {
        while (!_in.AtEnd)
        {
            if (_atLineStart && TryReadLineBlock())
            {
                continue;
            }

            _atLineStart = _atLineStart && _in.Current is ' ' or '\n';
            ReadNext();
        }

        return _out;
    }

    private bool TryReadLineBlock()
    {
        var lineEnd = _in.Text.IndexOf('\n', _in.Position, StringComparison.Ordinal);
        var line = _in.Text[_in.Position..(lineEnd < 0 ? _in.Text.Length : lineEnd)];
        if (HeadingPattern().Match(line) is { Success: true } heading)
        {
            _in.ReadLine();
            _out.AddBlock(new HeadingNode(Math.Min(heading.Groups["marks"].Length, 6), Nested(heading.Groups["text"].Value).FinishInline()));
            return true;
        }

        if (ListMarker().Match(line) is { Success: true } marker)
        {
            ReadList(marker);
            return true;
        }

        if (TermPattern().Match(line) is { Success: true } term)
        {
            _in.ReadLine();
            List<InlineNode> inlines =
                [new StrongNode(Nested(term.Groups["term"].Value).FinishInline()), new TextRunNode(": "), .. Nested(term.Groups["text"].Value).FinishInline()];
            _out.AddBlock(new ParagraphNode(inlines));
            return true;
        }

        return false;
    }

    private void ReadList(Match first)
    {
        var indent = first.Groups["indent"].Length;
        var ordered = first.Groups["mark"].Value != "-";
        var start = int.TryParse(first.Groups["mark"].Value.TrimEnd('.'), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;
        var items = new List<ListItemNode>();
        while (!_in.AtEnd)
        {
            var position = _in.Position;
            SkipBlankLines();

            var match = ListMarker().Match(PeekLine());
            if (!match.Success || match.Groups["indent"].Length != indent || (match.Groups["mark"].Value != "-") != ordered)
            {
                _in.Position = position;
                break;
            }

            items.Add(new ListItemNode(Nested(ReadItem(match, indent)).Finish()));
        }

        _out.AddBlock(new ListNode(ordered, items, start));
    }

    private void SkipBlankLines()
    {
        while (!_in.AtEnd && string.IsNullOrWhiteSpace(PeekLine()))
        {
            _in.ReadLine();
        }
    }

    private string PeekLine()
    {
        var end = _in.Text.IndexOf('\n', _in.Position, StringComparison.Ordinal);
        return _in.Text[_in.Position..(end < 0 ? _in.Text.Length : end)];
    }

    private string ReadItem(Match marker, int indent)
    {
        var body = new StringBuilder(_in.ReadLine()[marker.Length..]);
        while (!_in.AtEnd)
        {
            var line = PeekLine();
            var blank = string.IsNullOrWhiteSpace(line);
            if (blank ? !NextTextIsIndented(indent) : line.Length - line.TrimStart(' ').Length <= indent)
            {
                break;
            }

            _in.ReadLine();
            body.Append('\n').Append(blank ? string.Empty : line[(indent + 1)..]);
        }

        return body.ToString();
    }

    private bool NextTextIsIndented(int indent)
    {
        var next = _in.Position;
        while (next < _in.Text.Length && char.IsWhiteSpace(_in.Text[next]))
        {
            next++;
        }

        return next < _in.Text.Length && next - _in.Text.LastIndexOf('\n', next, StringComparison.Ordinal) - 1 > indent;
    }

    private void ReadNext()
    {
        switch (_in.Current)
        {
            case '/' when _in.Peek() == '/' && (_in.Position == 0 || _in.Text[_in.Position - 1] != ':'):
                _in.ReadLine();
                _atLineStart = true;
                break;
            case '/' when _in.Peek() == '*':
                _in.ReadUntil("*/");
                break;
            case '`':
                ReadRaw();
                break;
            case '#':
                ReadCode();
                break;
            case '*':
                ReadEmphasis('*');
                break;
            case '_':
                ReadEmphasis('_');
                break;
            case '$':
                ReadMath();
                break;
            case '\\':
                ReadEscape();
                break;
            case '<' when LabelPattern().Match(_in.Text, _in.Position) is { Success: true } label && label.Index == _in.Position:
                _in.Position += label.Length;
                break;
            case '\n':
                ReadLineEnd();
                break;
            default:
                ReadCharacter();
                break;
        }
    }

    private void ReadLineEnd()
    {
        _in.Position++;
        _atLineStart = true;
        if (string.IsNullOrWhiteSpace(PeekLine()))
        {
            _out.FlushParagraph();
            return;
        }

        _out.Append(' ');
    }

    private void ReadCharacter()
    {
        foreach (var (mark, text) in (ReadOnlySpan<(string, string)>)[("---", "—"), ("--", "–"), ("...", "…"), ("~", " ")])
        {
            if (_in.StartsWith(mark))
            {
                _out.Append(text);
                _in.Position += mark.Length;
                return;
            }
        }

        _out.Append(_in.Current);
        _in.Position++;
    }

    private void ReadRaw()
    {
        var ticks = _in.ReadWord(static c => c == '`');
        if (ticks.Length == 2)
        {
            return;
        }

        var content = _in.ReadUntil(ticks);
        if (ticks.Length == 1)
        {
            _out.Append(new CodeSpanNode(content));
            return;
        }

        var lineEnd = content.IndexOf('\n', StringComparison.Ordinal);
        if (lineEnd < 0)
        {
            _out.Append(new CodeSpanNode(InlineLanguagePattern().Replace(content, string.Empty).Trim()));
            return;
        }

        _out.AddBlock(new CodeBlockNode(content[(lineEnd + 1)..].TrimEnd(), content[..lineEnd]));
    }

    private void ReadEmphasis(char mark)
    {
        var start = _in.Position;
        var insideWord = start > 0 && char.IsLetterOrDigit(_in.Text[start - 1]) && char.IsLetterOrDigit(_in.Peek());
        var end = insideWord ? -1 : FindClosing(mark);
        if (end < 0)
        {
            _out.Append(mark);
            _in.Position++;
            return;
        }

        var content = Nested(_in.Text[(start + 1)..end]).FinishInline();
        _out.Append(mark == '*' ? new StrongNode(content) : new EmphasisNode(content));
        _in.Position = end + 1;
    }

    private int FindClosing(char mark)
    {
        for (var i = _in.Position + 1; i < _in.Text.Length; i++)
        {
            var c = _in.Text[i];
            if (c == '\\')
            {
                i++;
            }
            else if (c == '\n' && i + 1 < _in.Text.Length && _in.Text[i + 1] == '\n')
            {
                return -1;
            }
            else if (c == mark && !(i + 1 < _in.Text.Length && char.IsLetterOrDigit(_in.Text[i + 1]) && char.IsLetterOrDigit(_in.Text[i - 1])))
            {
                return i;
            }
        }

        return -1;
    }

    private void ReadMath()
    {
        _in.Position++;
        var expression = _in.ReadUntil("$");
        var node = new InlineMathNode(expression.Trim());
        if (expression.Length > 1 && char.IsWhiteSpace(expression[0]) && char.IsWhiteSpace(expression[^1]))
        {
            _out.AddBlock(new ParagraphNode([node]));
            return;
        }

        _out.Append(node);
    }

    private void ReadEscape()
    {
        _in.Position++;
        if (_in.AtEnd || char.IsWhiteSpace(_in.Current))
        {
            _out.Append(new LineBreakNode(isHard: true));
            return;
        }

        if (_in.StartsWith("u{"))
        {
            _in.Position++;
            var hex = _in.ReadBalanced('{', '}');
            if (int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code) && Rune.IsValid(code))
            {
                _out.Append(new Rune(code).ToString());
            }

            return;
        }

        _out.Append(_in.Current);
        _in.Position++;
    }

    [GeneratedRegex(@"^ *(?<marks>={1,6})\s+(?<text>\S.*?)\s*$")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"^(?<indent> *)(?<mark>-|\+|\d{1,9}\.) +(?=\S)")]
    private static partial Regex ListMarker();

    [GeneratedRegex(@"^ */ +(?<term>[^:]+): +(?<text>.*)$")]
    private static partial Regex TermPattern();

    [GeneratedRegex(@"<[\p{L}\d_][\w:.\-]*>")]
    private static partial Regex LabelPattern();

    [GeneratedRegex(@"^[\w+#-]+\s")]
    private static partial Regex InlineLanguagePattern();
}
