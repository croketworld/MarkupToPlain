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

namespace MarkupToPlain.Formats.ReStructuredText;

/// <summary>Line-based reStructuredText parser.</summary>
internal sealed partial class ReStructuredTextParser : LineMarkupParser
{
    private const string AdornmentCharacters = "=-~^\"'`#*+_:.!$%&,;<>?@|/\\";

    private static readonly HashSet<string> SilentDirectives = new(StringComparer.OrdinalIgnoreCase)
    {
        "contents", "sectnum", "meta", "role", "default-role", "highlight", "toctree", "index", "target-notes", "unicode", "class", "title"
    };

    private readonly RstState _state;

    public ReStructuredTextParser(LineMarkupContext context, IReadOnlyList<string> lines)
        : this(context, lines, new RstState())
    {
        foreach (var match in lines.Select(static l => TargetPattern().Match(l)).Where(static m => m.Success))
        {
            _state.Targets[match.Groups["name"].Value.Trim('`')] = match.Groups["url"].Value.Trim();
        }

        foreach (var match in lines.Select(static l => SubstitutionPattern().Match(l)).Where(static m => m.Success))
        {
            _state.Substitutions[match.Groups["name"].Value] = match.Groups["text"].Value.Trim();
        }

        for (var i = 0; i < lines.Count; i++)
        {
            if (ImageSubstitutionPattern().Match(lines[i]) is { Success: true } image)
            {
                var alternative = lines.Skip(i + 1).TakeWhile(static l => l.StartsWith(' ', StringComparison.Ordinal)).Select(static l => AlternativePattern().Match(l)).FirstOrDefault(static m => m.Success);
                _state.Images[image.Groups["name"].Value] = new ImageNode(image.Groups["path"].Value.Trim(), alternative?.Groups["alt"].Value.Trim());
            }
        }
    }

    private ReStructuredTextParser(LineMarkupContext context, IReadOnlyList<string> lines, RstState state)
        : base(context, lines) => _state = state;

    protected override Regex InlinePattern => InlineTokens();

    protected override LineMarkupParser CreateNested(IReadOnlyList<string> lines) => new ReStructuredTextParser(Context, lines, _state);

    protected override string Unescape(string text) => EscapePattern().Replace(text, "$1");

    protected override bool TryReadBlock(string line)
    {
        var trimmed = line.Trim();
        return TryReadHeading(line, trimmed) ||
            (!InParagraph && (TryReadTable(trimmed) || TryReadQuote(line))) ||
            TryReadExplicitMarkup(line, trimmed) ||
            (!InParagraph && (TryReadField(trimmed) || TryReadList(line) || TryReadLineBlock(trimmed) || TryReadDoctest(trimmed) || TryReadDefinition(line))) ||
            TryReadLiteral(trimmed);
    }

    private bool TryReadHeading(string line, string trimmed)
    {
        if (InParagraph || line[0] == ' ')
        {
            return false;
        }

        if (IsAdornment(trimmed) && PeekLine() is { } title && !IsBlank(title) && PeekLine(2) is { } closing &&
            closing.Trim().Length > 0 && IsAdornment(closing.Trim()) && closing.Trim()[0] == trimmed[0])
        {
            AddHeading(title.Trim(), string.Concat("over", trimmed[0]));
            Index += 3;
            return true;
        }

        if (!IsAdornment(trimmed) && PeekLine() is { } underline && IsUnderlineFor(underline.TrimEnd(), trimmed))
        {
            AddHeading(trimmed, underline[..1]);
            Index += 2;
            return true;
        }

        return TryReadTransition(trimmed);
    }

    private static bool IsUnderlineFor(string underline, string title) =>
        underline.Length >= 2 && IsAdornment(underline) && underline.Length >= Math.Min(title.Length, 4);

    private bool TryReadTransition(string trimmed)
    {
        if (InParagraph || trimmed.Length < 4 || !IsAdornment(trimmed) || !IsBlank(PeekLine() ?? string.Empty))
        {
            return false;
        }

        AddBlock(new ThematicBreakNode());
        return true;
    }

    private static bool IsAdornment(string text) =>
        text.Length > 0 && AdornmentCharacters.Contains(text[0], StringComparison.Ordinal) && text.All(c => c == text[0]);

    private void AddHeading(string title, string style)
    {
        var level = _state.HeadingStyles.IndexOf(style);
        if (level < 0)
        {
            _state.HeadingStyles.Add(style);
            level = _state.HeadingStyles.Count - 1;
        }

        Context.Title ??= title;
        AddBlock(new HeadingNode(Math.Clamp(level + 1, 1, 6), Inlines(title)));
    }

    private bool TryReadQuote(string line)
    {
        var indent = IndentOf(line);
        if (indent == 0)
        {
            return false;
        }

        var body = TakeIndented(1);
        AddBlock(new BlockQuoteNode(ParseNested(body)));
        return true;
    }

    private bool TryReadExplicitMarkup(string line, string trimmed)
    {
        if (InParagraph || line[0] == ' ' || (trimmed != ".." && !trimmed.StartsWith(".. ", StringComparison.Ordinal)))
        {
            return false;
        }

        if (trimmed == "..")
        {
            Index++;
            if (!IsBlank(PeekLine(0) ?? string.Empty))
            {
                TakeIndented(1);
            }

            return true;
        }

        Index++;
        var first = trimmed[3..].Trim();
        var body = TakeIndented(1);
        if (NoteDefinitionPattern().Match(first) is { Success: true } note)
        {
            List<string> noteLines = [note.Groups["text"].Value, .. body];
            Context.DefineNote(_state.ResolveDefinition(note.Groups["label"].Value), ParseNested(noteLines));
            return true;
        }

        if (first[0] == '|' && ImageSubstitutionPattern().IsMatch(trimmed))
        {
            return true;
        }

        if (DirectivePattern().Match(first) is { Success: true } directive)
        {
            ReadDirective(directive.Groups["name"].Value, directive.Groups["args"].Value.Trim(), body);
            return true;
        }

        if (Context.Options.IncludeComments && !first.StartsWith('_', StringComparison.Ordinal) && !first.StartsWith('|', StringComparison.Ordinal))
        {
            AddBlock(new UnknownNode("rst", "comment", first));
        }

        return true;
    }

    private void ReadDirective(string name, string argument, List<string> body)
    {
        var options = TakeOptions(body);
        switch (name.ToUpperInvariant())
        {
            case "INCLUDE" or "RAW" or "LITERALINCLUDE":
                Context.IgnoredExternalContent++;
                break;
            case "CODE-BLOCK" or "CODE" or "SOURCECODE" or "PARSED-LITERAL":
                AddBlock(new CodeBlockNode(string.Join('\n', body), argument));
                break;
            case "MATH":
                AddBlock(new ParagraphNode([new InlineMathNode(string.Join(' ', body.Prepend(argument)).Trim())]));
                break;
            case "IMAGE" or "FIGURE":
                AddBlock(new ParagraphNode([new ImageNode(argument, options.GetValueOrDefault("alt"))]));
                AddBlocks(ParseNested(body));
                break;
            case "LIST-TABLE":
                AddListTable(argument, options, body);
                break;
            case "CSV-TABLE":
                AddCsvTable(argument, options, body);
                break;
            case "TABLE" or "RUBRIC" or "TOPIC" or "SIDEBAR":
                AddTitled(argument, body);
                break;
            default:
                AddOtherDirective(name, argument, body);
                break;
        }
    }

    private void AddTitled(string title, List<string> body)
    {
        if (title.Length > 0)
        {
            AddBlock(new ParagraphNode(Inlines(title)));
        }

        AddBlocks(ParseNested(body));
    }

    private void AddOtherDirective(string name, string argument, List<string> body)
    {
        if (SilentDirectives.Contains(name))
        {
            return;
        }

        List<string> content = argument.Length > 0 ? [argument, .. body] : body;
        var blocks = ParseNested(content);
        if (blocks.Count > 0)
        {
            AddBlock(new BlockQuoteNode(blocks));
        }
    }

    private void AddListTable(string caption, Dictionary<string, string> options, List<string> body)
    {
        var rows = new List<TableRowNode>();
        var headerRows = ParseCount(options.GetValueOrDefault("header-rows"));
        if (ParseNested(body).OfType<ListNode>().FirstOrDefault() is { } outer)
        {
            foreach (var row in outer.Items.Select(static item => item.Children.OfType<ListNode>().FirstOrDefault()))
            {
                var isHeader = rows.Count < headerRows;
                rows.Add(new TableRowNode((row?.Items ?? []).Select(cell => new TableCellNode(cell.Children, isHeader)).ToArray(), isHeader));
            }
        }

        AddBlock(new TableNode(rows, caption));
    }

    private void AddCsvTable(string caption, Dictionary<string, string> options, List<string> body)
    {
        var lines = body.Where(static l => !IsBlank(l)).ToList();
        var headerRows = ParseCount(options.GetValueOrDefault("header-rows"));
        if (options.TryGetValue("header", out var header))
        {
            lines.Insert(0, header);
            headerRows = 1;
        }

        var rows = lines.Select(static l => (IReadOnlyList<string>)CsvCellPattern().Matches(l)
            .Select(static m => m.Groups["quoted"].Success ? m.Groups["quoted"].Value.Replace("\"\"", "\"", StringComparison.Ordinal) : m.Groups["plain"].Value)
            .ToArray()).ToArray();
        AddBlock(TableFactory.Create(rows, headerRows, Inlines, caption));
    }

    private static int ParseCount(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : 0;

    private static Dictionary<string, string> TakeOptions(List<string> body)
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (body.Count > 0 && FieldPattern().Match(body[0]) is { Success: true } option)
        {
            options[option.Groups["name"].Value] = option.Groups["value"].Value.Trim();
            body.RemoveAt(0);
        }

        while (body.Count > 0 && IsBlank(body[0]))
        {
            body.RemoveAt(0);
        }

        return options;
    }

    private bool TryReadField(string trimmed)
    {
        var match = FieldPattern().Match(trimmed);
        if (!match.Success)
        {
            return false;
        }

        Index++;
        List<string> value = [match.Groups["value"].Value.Trim(), .. TakeIndented(1)];
        var text = string.Join(' ', value).Trim();
        var name = match.Groups["name"].Value;
        if (Output.All(static b => b is HeadingNode) && Context.Depth == 0)
        {
            StoreDocumentField(name, text);
            return true;
        }

        AddBlock(new ParagraphNode([new StrongNode([new TextRunNode(name)]), new TextRunNode(": "), .. Inlines(text)]));
        return true;
    }

    private void StoreDocumentField(string name, string text)
    {
        Context.Properties[name] = text;
        if (name.Equals("author", StringComparison.OrdinalIgnoreCase) || name.Equals("authors", StringComparison.OrdinalIgnoreCase))
        {
            Context.Author = text;
        }
    }

    private bool TryReadList(string line)
    {
        if (!ListMarker().IsMatch(line))
        {
            return false;
        }

        ReadIndentedList(ListMarker(), static m => m.Groups["number"].Success
            ? (true, Math.Max(ParseCount(m.Groups["number"].Value), m.Groups["number"].Value == "0" ? 0 : 1))
            : (false, 1));
        return true;
    }

    private bool TryReadLineBlock(string trimmed)
    {
        if (!trimmed.StartsWith("| ", StringComparison.Ordinal))
        {
            return false;
        }

        var inlines = new List<InlineNode>();
        while (Index < Lines.Count && Lines[Index].Trim() is { Length: > 0 } text && text[0] == '|')
        {
            if (inlines.Count > 0)
            {
                inlines.Add(new LineBreakNode(isHard: true));
            }

            inlines.AddRange(Inlines(text[1..].Trim()));
            Index++;
        }

        AddBlock(new ParagraphNode(inlines));
        return true;
    }

    private bool TryReadDoctest(string trimmed)
    {
        if (!trimmed.StartsWith(">>> ", StringComparison.Ordinal))
        {
            return false;
        }

        var code = new List<string>();
        while (Index < Lines.Count && !IsBlank(Lines[Index]))
        {
            code.Add(Lines[Index++]);
        }

        AddBlock(new CodeBlockNode(string.Join('\n', code)));
        return true;
    }

    private bool TryReadDefinition(string line)
    {
        if (line.TrimEnd().EndsWith("::", StringComparison.Ordinal) || PeekLine() is not { } next || IsBlank(next) || IndentOf(next) == 0)
        {
            return false;
        }

        Index++;
        AddBlock(new ParagraphNode(Inlines(line.Trim())));
        AddBlocks(ParseNested(TakeIndented(1)));
        return true;
    }

    private bool TryReadLiteral(string trimmed)
    {
        if (!trimmed.EndsWith("::", StringComparison.Ordinal))
        {
            return false;
        }

        var next = Index + 1;
        while (next < Lines.Count && IsBlank(Lines[next]))
        {
            next++;
        }

        if (next >= Lines.Count || IndentOf(Lines[next]) == 0)
        {
            return false;
        }

        if (trimmed.Length > 2)
        {
            AddParagraphLine(trimmed[^3] == ' ' ? trimmed[..^2] : trimmed[..^1]);
        }

        Index = next;
        AddBlock(new CodeBlockNode(string.Join('\n', TakeIndented(1))));
        return true;
    }

    private bool TryReadTable(string trimmed)
    {
        if (GridBorderPattern().IsMatch(trimmed))
        {
            ReadGridTable();
            return true;
        }

        if (!SimpleBorderPattern().IsMatch(trimmed))
        {
            return false;
        }

        ReadSimpleTable(trimmed);
        return true;
    }

    private void ReadSimpleTable(string border)
    {
        var columns = SimpleColumnPattern().Matches(border).Select(static m => m.Index).ToArray();
        var rows = new List<string[]>();
        var headerRows = 0;
        Index++;
        while (Index < Lines.Count)
        {
            var line = Lines[Index++].TrimEnd();
            if (SimpleBorderPattern().IsMatch(line.Trim()))
            {
                if (IsBlank(PeekLine(0) ?? string.Empty))
                {
                    break;
                }

                headerRows = rows.Count;
                continue;
            }

            if (IsBlank(line) || line.Trim().All(static c => c is '-' or ' '))
            {
                continue;
            }

            AddSimpleRow(line, columns, rows, headerRows);
        }

        AddBlock(TableFactory.Create(rows, headerRows, Inlines));
    }

    private static void AddSimpleRow(string line, int[] columns, List<string[]> rows, int headerRows)
    {
        var cells = columns.Select((start, i) => Slice(line, start, i + 1 < columns.Length ? columns[i + 1] : int.MaxValue)).ToArray();
        if (cells[0].Length > 0 || rows.Count == headerRows)
        {
            rows.Add(cells);
            return;
        }

        for (var i = 0; i < cells.Length; i++)
        {
            rows[^1][i] = string.Concat(rows[^1][i], " ", cells[i]).Trim();
        }
    }

    private static string Slice(string line, int start, int end) =>
        start >= line.Length ? string.Empty : line[start..Math.Min(end, line.Length)].Trim();

    private void ReadGridTable()
    {
        var rows = new List<TableRowNode>();
        var pending = new List<List<string>>();
        var headerRows = 0;
        while (Index < Lines.Count && Lines[Index].Trim() is { Length: > 0 } line && line[0] is '+' or '|')
        {
            var text = Lines[Index++].Trim();
            if (text[0] == '|')
            {
                AddGridLine(text, pending);
                continue;
            }

            FlushGridRow(pending, rows);
            headerRows = text.Contains('=', StringComparison.Ordinal) ? rows.Count : headerRows;
        }

        FlushGridRow(pending, rows);
        AddBlock(new TableNode(rows.Select((row, i) => i < headerRows
            ? new TableRowNode(row.Cells.Select(static c => new TableCellNode(c.Blocks, isHeader: true)).ToArray(), isHeader: true)
            : row).ToArray()));
    }

    private static void AddGridLine(string text, List<List<string>> pending)
    {
        var cells = text.Trim('|').Split('|');
        for (var i = 0; i < cells.Length; i++)
        {
            if (pending.Count <= i)
            {
                pending.Add([]);
            }

            pending[i].Add(cells[i].TrimEnd());
        }
    }

    private void FlushGridRow(List<List<string>> pending, List<TableRowNode> rows)
    {
        if (pending.Count > 0)
        {
            rows.Add(new TableRowNode(pending.Select(cell => new TableCellNode(ParseNested(Dedent(cell)))).ToArray()));
            pending.Clear();
        }
    }

    protected override void AppendMatch(Match match, List<InlineNode> output)
    {
        if (match.Value[0] == '\\')
        {
            output.Add(new TextRunNode(Unescape(match.Value)));
        }
        else if (match.Groups["code"].Success)
        {
            output.Add(new CodeSpanNode(match.Groups["code"].Value));
        }
        else if (match.Groups["role"].Success)
        {
            AppendRole(match.Groups["role"].Value, match.Groups["roletext"].Value, output);
        }
        else if (match.Groups["ltarget"].Success)
        {
            output.Add(new LinkNode(match.Groups["ltarget"].Value, Inlines(match.Groups["llabel"].Value.Trim())));
        }
        else if (match.Groups["note"].Success)
        {
            output.Add(Context.ReferenceNote(_state.ResolveReference(match.Groups["note"].Value)));
        }
        else if (match.Groups["strong"].Success)
        {
            output.Add(new StrongNode(Inlines(match.Groups["strong"].Value)));
        }
        else if (match.Groups["em"].Success)
        {
            output.Add(new EmphasisNode(Inlines(match.Groups["em"].Value)));
        }
        else
        {
            AppendReference(match, output);
        }
    }

    private void AppendReference(Match match, List<InlineNode> output)
    {
        if (match.Groups["sub"].Success)
        {
            var name = match.Groups["sub"].Value;
            if (_state.Images.TryGetValue(name, out var image))
            {
                output.Add(image);
                return;
            }

            output.Add(new TextRunNode(_state.Substitutions.GetValueOrDefault(name, match.Value)));
            return;
        }

        var label = match.Groups["ref"].Success ? match.Groups["ref"].Value : match.Groups["word"].Value;
        if (_state.Targets.TryGetValue(label, out var url) && url.Length > 0)
        {
            output.Add(new LinkNode(url, [new TextRunNode(label)]));
            return;
        }

        output.Add(new TextRunNode(match.Groups["ref"].Success ? label : match.Value));
    }

    private void AppendRole(string role, string text, List<InlineNode> output)
    {
        switch (role.ToUpperInvariant())
        {
            case "MATH":
                output.Add(new InlineMathNode(text));
                break;
            case "LITERAL":
                output.Add(new CodeSpanNode(Unescape(text)));
                break;
            case "CODE" or "SAMP" or "FILE" or "FUNC" or "CLASS" or "MOD":
                output.Add(new CodeSpanNode(text));
                break;
            default:
                output.Add(new TextRunNode(Unescape(RoleTargetPattern().Replace(text, string.Empty))));
                break;
        }
    }

    [GeneratedRegex(@"^\.\. _(?<name>`[^`]+`|[^:]+):\s+(?<url>\S.*)$")]
    private static partial Regex TargetPattern();

    [GeneratedRegex(@"^\.\. \|(?<name>[^|]+)\| replace::\s*(?<text>.+)$")]
    private static partial Regex SubstitutionPattern();

    [GeneratedRegex(@"^\.\. \|(?<name>[^|]+)\| image::\s*(?<path>\S.*)$")]
    private static partial Regex ImageSubstitutionPattern();

    [GeneratedRegex(@"^\s+:alt:\s*(?<alt>\S.*)$")]
    private static partial Regex AlternativePattern();

    [GeneratedRegex(@"^\[(?<label>[^\]\s]+)\](?:\s+(?<text>.*))?$")]
    private static partial Regex NoteDefinitionPattern();

    [GeneratedRegex(@"^(?:\|[^|]+\|\s+)?(?<name>[A-Za-z][\w:.+-]*?)::(?:\s+(?<args>.*))?$")]
    private static partial Regex DirectivePattern();

    [GeneratedRegex(@"^:(?<name>[^:\s`][^:`]*):(?:\s+(?<value>.*))?$")]
    private static partial Regex FieldPattern();

    [GeneratedRegex(@"^ *(?:[-*+•]|\(?(?<number>\d{1,9}|#)[.)]) +(?=\S)")]
    private static partial Regex ListMarker();

    [GeneratedRegex(@"^\+(?:[-=]+\+)+$")]
    private static partial Regex GridBorderPattern();

    [GeneratedRegex(@"^=+(?: +=+)+$")]
    private static partial Regex SimpleBorderPattern();

    [GeneratedRegex(@"=+")]
    private static partial Regex SimpleColumnPattern();

    [GeneratedRegex(@"\s*(?:""(?<quoted>(?:[^""]|"""")*)""|(?<plain>[^,]+))\s*(?:,|$)")]
    private static partial Regex CsvCellPattern();

    [GeneratedRegex(@"\s*<[^>]+>\s*$")]
    private static partial Regex RoleTargetPattern();

    [GeneratedRegex(@"\\(?:(\S)|\s)")]
    private static partial Regex EscapePattern();

    [GeneratedRegex(
        @"\\.|``(?<code>.+?)``(?!`)|:(?<role>[A-Za-z][\w:.+-]*):`(?<roletext>(?:\\.|[^`\\])+)`|`(?<llabel>[^`<]*)<(?<ltarget>[^>`]+)>`__?|`(?<ref>[^`]+)`(?:__?)?|\[(?<note>#?[\w.*-]*)\]_(?!\w)|\|(?<sub>[^|\s][^|]*)\|_{0,2}|\*\*(?=\S)(?<strong>.+?)(?<=\S)\*\*|(?<![\w*])\*(?=[^\s*])(?<em>.+?)(?<=[^\s\\])\*(?!\w)|(?<![\w`])(?<word>\w[\w.-]*\w|\w)__?(?!\w)")]
    private static partial Regex InlineTokens();

    private sealed class RstState
    {
        private int _automaticReferences;
        private int _automaticDefinitions;

        public List<string> HeadingStyles { get; } = [];

        public Dictionary<string, string> Targets { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, ImageNode> Images { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> Substitutions { get; } = new(StringComparer.Ordinal);

        public string ResolveReference(string label) => Resolve(label, ref _automaticReferences);

        public string ResolveDefinition(string label) => Resolve(label, ref _automaticDefinitions);

        private static string Resolve(string label, ref int counter)
        {
            if (label is "#" or "*" or "")
            {
                counter++;
                return counter.ToString(CultureInfo.InvariantCulture);
            }

            return label.TrimStart('#');
        }
    }
}
