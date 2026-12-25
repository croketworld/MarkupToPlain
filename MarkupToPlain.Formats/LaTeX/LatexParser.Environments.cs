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

namespace MarkupToPlain.Formats.LaTeX;

/// <summary>Environments: lists, code, tables and formulas.</summary>
internal sealed partial class LatexParser
{
    private void ReadEnvironment(string name)
    {
        if (name is "verbatim" or "Verbatim" or "lstlisting" or "minted" or "Highlighting" or "alltt")
        {
            ReadCode(name);
            return;
        }

        var body = ReadEnvironmentBody(name);
        switch (name.TrimEnd('*'))
        {
            case "itemize" or "enumerate" or "description":
                _out.AddBlock(ReadList(name, body));
                break;
            case "quote" or "quotation" or "verse" or "displayquote":
                _out.AddBlock(new BlockQuoteNode(Blocks(body)));
                break;
            case "tabular" or "tabularx" or "longtable" or "tabu" or "supertabular" or "xltabular" or "tblr":
                ReadTable(name, body);
                break;
            case "equation" or "align" or "gather" or "multline" or "displaymath" or "math" or "eqnarray" or "flalign":
                AddDisplayMath(MathLabelPattern().Replace(body, string.Empty));
                break;
            case "comment" or "filecontents":
                break;
            case "tikzpicture" or "picture" or "pspicture":
                _context.UnknownCommands++;
                break;
            default:
                _out.FlushParagraph();
                _out.Merge(Nested(SkipEnvironmentArguments(name, body)));
                _out.FlushParagraph();
                break;
        }
    }

    private string ReadEnvironmentBody(string name)
    {
        var begin = string.Concat("\\begin{", name, "}");
        var end = string.Concat("\\end{", name, "}");
        var start = _in.Position;
        var depth = 1;
        var cursor = start;
        while (depth > 0)
        {
            var close = _in.Text.IndexOf(end, cursor, StringComparison.Ordinal);
            if (close < 0)
            {
                _in.Position = _in.Text.Length;
                return _in.Text[start..];
            }

            var open = _in.Text.IndexOf(begin, cursor, close - cursor, StringComparison.Ordinal);
            depth += open >= 0 ? 1 : -1;
            cursor = open >= 0 ? open + begin.Length : close + end.Length;
        }

        _in.Position = cursor;
        return _in.Text[start..(cursor - end.Length)];
    }

    private static string SkipEnvironmentArguments(string name, string body)
    {
        var scanner = new TextScanner(body);
        var groups = name switch
        {
            "minipage" or "multicols" or "thebibliography" or "adjustbox" => 1,
            "wrapfigure" or "wraptable" => 2,
            _ => 0
        };
        scanner.SkipSpaces();
        while (scanner.Current == '[')
        {
            scanner.ReadBalanced('[', ']');
        }

        for (var i = 0; i < groups && scanner.Current == '{'; i++)
        {
            scanner.ReadBalanced('{', '}');
        }

        return body[scanner.Position..];
    }

    private void ReadCode(string name)
    {
        var arguments = string.Empty;
        if (_in.Current == '[')
        {
            arguments = _in.ReadBalanced('[', ']');
        }

        string? language = LanguagePattern().Match(arguments).Groups["lang"].Value;
        if (name == "minted")
        {
            language = ReadArgument();
        }

        var code = _in.ReadUntil(string.Concat("\\end{", name, "}")).Trim('\n', '\r');
        _out.AddBlock(new CodeBlockNode(name == "Highlighting" ? RemoveHighlighting(code) : code, language));
    }

    private static string RemoveHighlighting(string code)
    {
        string previous;
        do
        {
            previous = code;
            code = HighlightTokenPattern().Replace(code, "$1");
        }
        while (!string.Equals(previous, code, StringComparison.Ordinal));

        return HighlightEscapePattern().Replace(
            code.Replace("\\textbackslash{}", "\\", StringComparison.Ordinal).Replace("\\textquotesingle{}", "'", StringComparison.Ordinal), "$1");
    }

    private ListNode ReadList(string name, string body)
    {
        var items = new List<ListItemNode>();
        foreach (var part in SplitTopLevel(body, "\\item").Skip(1))
        {
            var scanner = new TextScanner(part);
            scanner.SkipWhiteSpace();
            var label = scanner.Current == '[' ? scanner.ReadBalanced('[', ']') : null;
            items.Add(CreateItem(label, part[scanner.Position..]));
        }

        return new ListNode(name.StartsWith("enumerate", StringComparison.Ordinal), items);
    }

    private ListItemNode CreateItem(string? label, string text)
    {
        bool? isChecked = label is null ? null : CheckedLabelPattern().IsMatch(label) ? true : label.Contains("square", StringComparison.Ordinal) ? false : null;
        var blocks = Blocks(text);
        if (label is null || isChecked is not null)
        {
            return new ListItemNode(blocks, isChecked);
        }

        List<InlineNode> term = [new StrongNode(Inline(label))];
        if (blocks.Count > 0 && blocks[0] is ParagraphNode first)
        {
            blocks[0] = new ParagraphNode([.. term, new TextRunNode(" "), .. first.Inlines]);
        }
        else
        {
            blocks.Insert(0, new ParagraphNode(term));
        }

        return new ListItemNode(blocks);
    }

    private void ReadTable(string name, string body)
    {
        var scanner = new TextScanner(body);
        scanner.SkipWhiteSpace();
        while (scanner.Current == '[')
        {
            scanner.ReadBalanced('[', ']');
        }

        var groups = name is "tabularx" or "tabular*" or "xltabular" ? 2 : 1;
        for (var i = 0; i < groups && scanner.Current == '{'; i++)
        {
            scanner.ReadBalanced('{', '}');
            scanner.SkipWhiteSpace();
        }

        var content = RemoveRepeatedHeader(StripComments(body[scanner.Position..]));
        var headerEnd = HeaderEndPattern().Match(content);
        var rows = new List<TableRowNode>();
        if (headerEnd.Success)
        {
            AddRows(content[..headerEnd.Index], isHeader: true, rows);
            content = content[(headerEnd.Index + headerEnd.Length)..];
        }

        AddRows(content, isHeader: false, rows);
        _out.AddBlock(new TableNode(rows));
    }

    /// <summary>A long table can write its header twice: for the first page and for the others.</summary>
    private static string RemoveRepeatedHeader(string content)
    {
        var first = content.IndexOf("\\endfirsthead", StringComparison.Ordinal);
        var second = content.IndexOf("\\endhead", StringComparison.Ordinal);
        return first >= 0 && second > first ? string.Concat(content[..first], content[second..]) : content;
    }

    private void AddRows(string content, bool isHeader, List<TableRowNode> rows)
    {
        foreach (var row in SplitTopLevel(content.Replace("\\tabularnewline", "\\\\", StringComparison.Ordinal), "\\\\"))
        {
            var text = TableRulePattern().Replace(row, string.Empty).Trim();
            if (text.StartsWith("\\caption", StringComparison.Ordinal))
            {
                _out.Merge(Nested(text));
                continue;
            }

            if (text.Length > 0)
            {
                rows.Add(new TableRowNode(SplitTopLevel(text, "&").Select(cell => new TableCellNode(Blocks(cell), isHeader)).ToArray(), isHeader));
            }
        }
    }

    /// <summary>Splits on a mark, leaving alone the ones inside braces or inner environments.</summary>
    private static List<string> SplitTopLevel(string text, string separator)
    {
        var parts = new List<string>();
        var scanner = new TextScanner(text);
        var start = 0;
        var depth = 0;
        while (!scanner.AtEnd)
        {
            if (depth == 0 && scanner.StartsWith(separator) && IsWholeCommand(scanner, separator))
            {
                parts.Add(text[start..scanner.Position]);
                scanner.Position += separator.Length;
                start = scanner.Position;
                continue;
            }

            depth += scanner.StartsWith("\\begin{") ? 1 : scanner.StartsWith("\\end{") ? -1 : 0;
            if (scanner.Current == '{')
            {
                scanner.ReadBalanced('{', '}');
                continue;
            }

            scanner.Position += scanner.Current == '\\' && !char.IsAsciiLetter(scanner.Peek()) ? 2 : 1;
        }

        parts.Add(text[Math.Min(start, text.Length)..]);
        return parts;
    }

    private static bool IsWholeCommand(TextScanner scanner, string separator) =>
        !char.IsAsciiLetter(separator[^1]) || !char.IsAsciiLetter(scanner.Peek(separator.Length));

    [GeneratedRegex(@"language=\{?(?<lang>[\w+#-]+)")]
    private static partial Regex LanguagePattern();

    [GeneratedRegex(@"\\[A-Za-z]+Tok\{((?:[^{}\\]|\\.)*)\}")]
    private static partial Regex HighlightTokenPattern();

    [GeneratedRegex(@"\\([{}_#$%&])")]
    private static partial Regex HighlightEscapePattern();

    [GeneratedRegex(@"boxtimes|checkmark|CheckedBox|XBox")]
    private static partial Regex CheckedLabelPattern();

    [GeneratedRegex(@"\\label\{[^}]*\}|\\nonumber|\\notag")]
    private static partial Regex MathLabelPattern();

    [GeneratedRegex(@"\\midrule(?:\s*\\noalign\{\})?(?:\s*\\end(?:first)?head)?|\\end(?:first)?head")]
    private static partial Regex HeaderEndPattern();

    [GeneratedRegex(@"\\(?:toprule|midrule|bottomrule|hline|endhead|endfirsthead|endfoot|endlastfoot)(?:\[[^\]]*\])?(?![A-Za-z])|\\noalign\{[^}]*\}|\\cline\{[^}]*\}|\\cmidrule(?:\([^)]*\))?\{[^}]*\}|^\s*\[[^\]]*\]")]
    private static partial Regex TableRulePattern();
}