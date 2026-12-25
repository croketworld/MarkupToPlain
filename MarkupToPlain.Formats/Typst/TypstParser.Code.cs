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

/// <summary>Code after "#": rules are skipped and functions give the content they receive.</summary>
internal sealed partial class TypstParser
{
    private void ReadCode()
    {
        _in.Position++;
        if (_in.Current is '(' or '{' or '"')
        {
            ReadExpression();
            return;
        }

        var name = _in.ReadWord(static c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.');
        var trailing = name.Length - name.TrimEnd('.').Length;
        _in.Position -= trailing;
        name = name[..^trailing];
        if (name.Length == 0)
        {
            _out.Append('#');
            return;
        }

        if (name is "let" or "set" or "show" or "import" or "include" or "if" or "for" or "while" or "context" or "return")
        {
            ReadStatement(name);
            return;
        }

        var arguments = _in.Current == '(' ? SplitArguments(_in.ReadBalanced('(', ')', skipStrings: true)) : [];
        while (_in.Current == '[')
        {
            arguments.Add((null, string.Concat("[", _in.ReadBalanced('[', ']'), "]")));
        }

        if (_in.Current == ';')
        {
            _in.Position++;
        }

        Evaluate(name, arguments);
    }

    private void ReadExpression()
    {
        if (_in.Current == '"')
        {
            _in.Position++;
            _out.Append(_in.ReadUntil("\""));
            return;
        }

        _context.UnknownCommands++;
        _in.ReadBalanced(_in.Current, _in.Current == '(' ? ')' : '}', skipStrings: true);
    }

    private void ReadStatement(string name)
    {
        var start = _in.Position;
        while (!_in.AtEnd && _in.Current is not ('\n' or ';'))
        {
            switch (_in.Current)
            {
                case '(':
                    _in.ReadBalanced('(', ')', skipStrings: true);
                    break;
                case '{':
                    _in.ReadBalanced('{', '}', skipStrings: true);
                    break;
                case '[':
                    _in.ReadBalanced('[', ']');
                    break;
                default:
                    _in.Position++;
                    break;
            }
        }

        var statement = _in.Text[start..Math.Min(_in.Position, _in.Text.Length)];
        if (_in.Current == ';')
        {
            _in.Position++;
        }

        switch (name)
        {
            case "import" or "include":
                _context.IgnoredExternalContent++;
                break;
            case "set" or "show":
                ReadDocumentData(statement);
                break;
            case "if" or "for" or "while" or "context":
                _context.UnknownCommands++;
                break;
        }
    }

    private void ReadDocumentData(string statement)
    {
        if (TitlePattern().Match(statement) is { Success: true } title)
        {
            _context.Title ??= title.Groups["value"].Value;
        }

        if (AuthorPattern().Match(statement) is { Success: true } author)
        {
            _context.Author ??= author.Groups["value"].Value;
        }

        if (LanguagePattern().Match(statement) is { Success: true } language)
        {
            _context.Language ??= language.Groups["value"].Value;
        }
    }

    private void Evaluate(string name, List<(string? Name, string Value)> arguments)
    {
        switch (name)
        {
            case "strong":
                _out.Append(new StrongNode(InlineContent(arguments)));
                break;
            case "emph":
                _out.Append(new EmphasisNode(InlineContent(arguments)));
                break;
            case "link":
                AppendLink(arguments);
                break;
            case "footnote":
                _out.Append(_context.AddInlineNote(Content(arguments).Finish()));
                break;
            case "quote" or "blockquote":
                _out.AddBlock(new BlockQuoteNode(Content(arguments).Finish()));
                break;
            case "heading":
                var level = int.TryParse(Named(arguments, "level"), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 1;
                _out.AddBlock(new HeadingNode(Math.Clamp(level, 1, 6), InlineContent(arguments)));
                break;
            case "list" or "enum":
                _out.AddBlock(new ListNode(name == "enum", Positional(arguments).Select(value => new ListItemNode(Value(value).Finish())).ToArray()));
                break;
            default:
                EvaluateBlock(name, arguments);
                break;
        }
    }

    private void EvaluateBlock(string name, List<(string? Name, string Value)> arguments)
    {
        switch (name)
        {
            case "table" or "grid":
                AddTable(arguments);
                break;
            case "image":
                _out.Append(new ImageNode(Unquote(Positional(arguments).FirstOrDefault() ?? string.Empty), Unquote(Named(arguments, "alt") ?? string.Empty)));
                break;
            case "figure":
                AddFigure(arguments);
                break;
            case "raw":
                AddRaw(arguments);
                break;
            case "line" or "horizontalrule":
                _out.AddBlock(new ThematicBreakNode());
                break;
            case "linebreak":
                _out.Append(new LineBreakNode(isHard: true));
                break;
            case "parbreak" or "pagebreak" or "colbreak" or "v":
                _out.FlushParagraph();
                break;
            case "h":
                _out.Append(' ');
                break;
            case "outline" or "bibliography" or "counter" or "state" or "metadata" or "label":
                break;
            default:
                AddUnknown(name, arguments);
                break;
        }
    }

    private void AddUnknown(string name, List<(string? Name, string Value)> arguments)
    {
        _context.UnknownCommands += name is "text" or "block" or "box" or "align" or "underline" or "highlight" or "strike" or "smallcaps" or "sub" or "super" or "par"
            or "stack" or "columns" or "pad" or "center" or "upper" or "lower" ? 0 : 1;
        _out.Merge(Content(arguments));
    }

    private void AppendLink(List<(string? Name, string Value)> arguments)
    {
        var values = Positional(arguments).ToArray();
        if (values.Length == 0)
        {
            return;
        }

        var target = Unquote(values[0]);
        _out.Append(new LinkNode(target, values.Length > 1 ? Value(values[1]).FinishInline() : [new TextRunNode(target)]));
    }

    private void AddFigure(List<(string? Name, string Value)> arguments)
    {
        _out.FlushParagraph();
        _out.Merge(Content(arguments));
        if (Named(arguments, "caption") is { } caption)
        {
            _out.AddBlock(new ParagraphNode(Value(caption).FinishInline()));
        }
    }

    private void AddRaw(List<(string? Name, string Value)> arguments)
    {
        var code = Unquote(Positional(arguments).FirstOrDefault() ?? string.Empty);
        if (Named(arguments, "block") == "true")
        {
            _out.AddBlock(new CodeBlockNode(code, Unquote(Named(arguments, "lang") ?? string.Empty)));
            return;
        }

        _out.Append(new CodeSpanNode(code));
    }

    private void AddTable(List<(string? Name, string Value)> arguments)
    {
        var header = new List<TableCellNode>();
        var body = new List<TableCellNode>();
        foreach (var value in Positional(arguments))
        {
            if (value.StartsWith("table.header(", StringComparison.Ordinal))
            {
                var inner = new TextScanner(value) { Position = "table.header".Length }.ReadBalanced('(', ')', skipStrings: true);
                header.AddRange(Positional(SplitArguments(inner)).Select(cell => new TableCellNode(Value(cell).Finish(), isHeader: true)));
            }
            else if (!value.StartsWith("table.hline", StringComparison.Ordinal) && !value.StartsWith("table.vline", StringComparison.Ordinal))
            {
                body.Add(new TableCellNode(Value(value).Finish()));
            }
        }

        var columns = CountColumns(Named(arguments, "columns"));
        var rows = header.Chunk(columns).Select(static cells => new TableRowNode(cells, isHeader: true))
            .Concat(body.Chunk(columns).Select(static cells => new TableRowNode(cells)));
        _out.AddBlock(new TableNode(rows.ToArray()));
    }

    private static int CountColumns(string? value)
    {
        if (value is null)
        {
            return 1;
        }

        var repeated = LeadingNumberPattern().Match(value);
        if (repeated.Success)
        {
            return Math.Clamp(int.Parse(repeated.Value, CultureInfo.InvariantCulture), 1, 1000);
        }

        return value.StartsWith('(', StringComparison.Ordinal) ? Math.Max(1, SplitArguments(value.Trim('(', ')')).Count) : 1;
    }

    private FlowBuilder Content(List<(string? Name, string Value)> arguments)
    {
        var flow = new FlowBuilder();
        foreach (var value in Positional(arguments))
        {
            flow.Merge(Value(value));
        }

        return flow;
    }

    private List<InlineNode> InlineContent(List<(string? Name, string Value)> arguments) => Content(arguments).FinishInline();

    private static IEnumerable<string> Positional(List<(string? Name, string Value)> arguments) =>
        arguments.Where(static a => a.Name is null).Select(static a => a.Value);

    private static string? Named(List<(string? Name, string Value)> arguments, string name) =>
        arguments.Where(a => a.Name == name).Select(static a => a.Value).FirstOrDefault();

    /// <summary>Gives the content of an argument: text in brackets or quotes, or another function.</summary>
    private FlowBuilder Value(string value)
    {
        if (value.StartsWith('[', StringComparison.Ordinal))
        {
            return Nested(value[1..^1]);
        }

        if (FunctionPattern().IsMatch(value))
        {
            return Nested(string.Concat("#", value));
        }

        var flow = new FlowBuilder();
        if (value.StartsWith('"', StringComparison.Ordinal))
        {
            flow.Append(Unquote(value));
        }
        else if (value.StartsWith('$', StringComparison.Ordinal))
        {
            flow.Append(new InlineMathNode(value.Trim('$', ' ')));
        }

        return flow;
    }

    private static string Unquote(string value) =>
        value.Trim().Trim('"').Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\n", "\n", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);

    private static List<(string? Name, string Value)> SplitArguments(string text)
    {
        var arguments = new List<(string?, string)>();
        var scanner = new TextScanner(text);
        var start = 0;
        while (!scanner.AtEnd)
        {
            switch (scanner.Current)
            {
                case ',':
                    AddArgument(text[start..scanner.Position], arguments);
                    start = ++scanner.Position;
                    break;
                case '(':
                    scanner.ReadBalanced('(', ')', skipStrings: true);
                    break;
                case '{':
                    scanner.ReadBalanced('{', '}', skipStrings: true);
                    break;
                case '[':
                    scanner.ReadBalanced('[', ']');
                    break;
                case '"':
                    scanner.ReadBalanced('"', '"');
                    break;
                default:
                    scanner.Position++;
                    break;
            }
        }

        AddArgument(text[Math.Min(start, text.Length)..], arguments);
        return arguments;
    }

    private static void AddArgument(string text, List<(string?, string)> arguments)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return;
        }

        var named = NamedArgumentPattern().Match(trimmed);
        arguments.Add(named.Success ? (named.Groups["name"].Value, trimmed[named.Length..].Trim()) : (null, trimmed));
    }

    [GeneratedRegex(@"\btitle:\s*(?:\[(?<value>[^\]]+)\]|""(?<value>[^""]+)"")")]
    private static partial Regex TitlePattern();

    [GeneratedRegex(@"\b(?:author|name):\s*(?:\[(?<value>[^\]]+)\]|\(?""(?<value>[^""]+)"")")]
    private static partial Regex AuthorPattern();

    [GeneratedRegex(@"\blang:\s*""(?<value>[A-Za-z-]+)""")]
    private static partial Regex LanguagePattern();

    [GeneratedRegex(@"^\d{1,4}")]
    private static partial Regex LeadingNumberPattern();

    [GeneratedRegex(@"^[A-Za-z][\w.-]*[(\[]")]
    private static partial Regex FunctionPattern();

    [GeneratedRegex(@"^(?<name>[A-Za-z][\w-]*)\s*:\s*")]
    private static partial Regex NamedArgumentPattern();
}
