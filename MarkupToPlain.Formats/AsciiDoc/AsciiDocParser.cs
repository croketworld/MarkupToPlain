using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.AsciiDoc;

/// <summary>Line-based AsciiDoc parser.</summary>
internal sealed partial class AsciiDocParser(LineMarkupContext context, IReadOnlyList<string> lines) : LineMarkupParser(context, lines)
{
    private static readonly Dictionary<string, string> BuiltInAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["empty"] = string.Empty, ["sp"] = " ", ["nbsp"] = "\u00A0", ["zwsp"] = string.Empty, ["plus"] = "+", ["asterisk"] = "*",
        ["backtick"] = "`", ["caret"] = "^", ["tilde"] = "~", ["startsb"] = "[", ["endsb"] = "]", ["vbar"] = "|", ["amp"] = "&",
        ["lt"] = "<", ["gt"] = ">", ["apos"] = "'", ["quot"] = "\"", ["lsquo"] = "\u2018", ["rsquo"] = "\u2019", ["ldquo"] = "\u201C",
        ["rdquo"] = "\u201D", ["deg"] = "\u00B0", ["two-colons"] = "::", ["backslash"] = "\\"
    };

    private string _attributes = string.Empty;
    private bool _continueItem;

    protected override Regex InlinePattern => InlineTokens();

    protected override LineMarkupParser CreateNested(IReadOnlyList<string> lines) => new AsciiDocParser(Context, lines);

    protected override bool TryReadBlock(string line)
    {
        var trimmed = line.Trim();
        var isBlock = TryReadDirective(trimmed) ||
            TryReadHeading(line) ||
            TryReadAttributeEntry(trimmed) ||
            TryReadBlockAttributes(trimmed) ||
            TryReadDelimited(trimmed) ||
            TryReadListItem(trimmed) ||
            (!InParagraph && TryReadSimpleBlock(line, trimmed));
        if (!isBlock && !InParagraph && _continueItem)
        {
            ReadContinuedParagraph();
            return true;
        }

        return isBlock;
    }

    private void ReadContinuedParagraph()
    {
        var text = new List<string>();
        while (Index < Lines.Count && !IsBlank(Lines[Index]) && Lines[Index].Trim() != "+" && !ListMarker().IsMatch(Lines[Index].Trim()))
        {
            text.Add(Lines[Index++].Trim());
        }

        Emit([new ParagraphNode(Inlines(string.Join(' ', text)))]);
    }

    /// <summary>Adds blocks to the document, or to the last list item when a "+" line joined them.</summary>
    private void Emit(List<BlockNode> blocks)
    {
        if (_continueItem && Lists.HasItems)
        {
            Lists.AppendToLast(blocks);
        }
        else
        {
            AddBlocks(blocks);
        }

        _continueItem = false;
        _attributes = string.Empty;
    }

    private bool TryReadDirective(string trimmed)
    {
        if (trimmed.StartsWith("include::", StringComparison.OrdinalIgnoreCase))
        {
            FlushParagraph();
            Context.IgnoredExternalContent++;
            return true;
        }

        if (trimmed.StartsWith("//", StringComparison.Ordinal) && !trimmed.StartsWith("///", StringComparison.Ordinal))
        {
            if (Context.Options.IncludeComments)
            {
                AddBlock(new UnknownNode("asciidoc", "comment", trimmed[2..].Trim()));
            }
            else if (!InParagraph && Index > 0 && IsBlank(Lines[Index - 1]))
            {
                FlushLists(); // A comment after an empty line separates two lists.
            }

            return true;
        }

        return SilentMacroPattern().IsMatch(trimmed);
    }

    private bool TryReadHeading(string line)
    {
        var match = HeadingPattern().Match(line);
        if (!match.Success || InParagraph)
        {
            return false;
        }

        var level = match.Groups["marks"].Length;
        var text = match.Groups["text"].Value.Trim();
        AddBlock(new HeadingNode(Math.Min(level, 6), Inlines(text)));
        _attributes = string.Empty;
        _continueItem = false;
        Index++;
        if (level == 1 && Context.Title is null && Context.Depth == 0)
        {
            Context.Title = text;
            ReadAuthorLine();
        }

        return true;
    }

    private void ReadAuthorLine()
    {
        var match = AuthorPattern().Match(PeekLine(0) ?? string.Empty);
        if (!match.Success)
        {
            return;
        }

        Context.Author = match.Groups["name"].Value.Trim();
        AddBlock(new ParagraphNode([new TextRunNode(Context.Author)]));
        Index++;
        if (RevisionPattern().IsMatch(PeekLine(0) ?? string.Empty))
        {
            Index++;
        }
    }

    private bool TryReadAttributeEntry(string trimmed)
    {
        var match = AttributeEntryPattern().Match(trimmed);
        if (!match.Success || InParagraph)
        {
            return false;
        }

        var name = match.Groups["name"].Value.Trim('!');
        var value = match.Groups["value"].Value.Trim();
        Context.Properties[name] = value;
        if (name.Equals("author", StringComparison.OrdinalIgnoreCase))
        {
            Context.Author = value;
        }
        else if (name.Equals("lang", StringComparison.OrdinalIgnoreCase))
        {
            Context.Language = value;
        }

        return true;
    }

    private bool TryReadBlockAttributes(string trimmed)
    {
        if (InParagraph || !BlockAttributesPattern().IsMatch(trimmed) || IsBlank(PeekLine() ?? string.Empty))
        {
            return false;
        }

        _attributes = trimmed.Trim('[', ']');
        return true;
    }

    private bool TryReadDelimited(string trimmed)
    {
        if (trimmed == "|===")
        {
            var body = TakeUntil(static l => l.Trim() == "|===");
            Emit([ReadTable(body)]);
            return true;
        }

        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var code = TakeUntil(static l => l.Trim() == "```");
            Emit([new CodeBlockNode(string.Join('\n', code), trimmed[3..])]);
            return true;
        }

        if (!DelimiterPattern().IsMatch(trimmed))
        {
            return false;
        }

        FlushParagraph();
        var content = TakeUntil(l => l.TrimEnd() == trimmed);
        EmitDelimited(trimmed, content);
        return true;
    }

    private void EmitDelimited(string delimiter, List<string> content)
    {
        var mark = delimiter[0];
        var style = _attributes.Split(',')[0].Trim();
        if (mark == '/' || style.Equals("comment", StringComparison.OrdinalIgnoreCase))
        {
            _attributes = string.Empty;
            return;
        }

        if (mark == '+')
        {
            EmitPassthrough(style, content);
            return;
        }

        if (mark == '.' || (mark == '-' && delimiter.Length > 2))
        {
            Emit([new CodeBlockNode(string.Join('\n', content), ReadLanguage())]);
            return;
        }

        var nested = ParseNested(content);
        Emit(mark == '_' || style.Equals("quote", StringComparison.OrdinalIgnoreCase) ? [new BlockQuoteNode(nested)] : nested);
    }

    private void EmitPassthrough(string style, List<string> content)
    {
        if (style.Contains("math", StringComparison.OrdinalIgnoreCase) || style.Equals("stem", StringComparison.OrdinalIgnoreCase))
        {
            Emit([new ParagraphNode([new InlineMathNode(string.Join(' ', content).Trim())])]);
            return;
        }

        Context.IgnoredExternalContent++;
        _attributes = string.Empty;
    }

    private string? ReadLanguage()
    {
        var parts = _attributes.Split(',');
        return parts.Length > 1 && (parts[0].Trim() is "source" or "") ? parts[1].Trim() : null;
    }

    private bool TryReadListItem(string trimmed)
    {
        if (trimmed == "+" && Lists.HasItems)
        {
            _continueItem = true;
            return true;
        }

        var match = ListMarker().Match(trimmed);
        if (!match.Success)
        {
            return false;
        }

        FlushParagraph();
        if (!Lists.HasItems)
        {
            FlushLists();
        }

        var marker = match.Groups["marker"].Value;
        var ordered = marker[0] is '.' or '<' || char.IsAsciiDigit(marker[0]);
        var text = trimmed[match.Length..];
        var isChecked = ordered ? null : ReadCheckbox(ref text);
        Index++;
        var item = new List<string> { text.Trim() };
        while (Index < Lines.Count && !IsBlank(Lines[Index]) && Lines[Index].Trim() != "+" && !StartsBlock(Lines[Index].Trim()))
        {
            item.Add(Lines[Index++].Trim());
        }

        Lists.Add(LevelOf(marker), ordered, [new ParagraphNode(Inlines(string.Join(' ', item)))], isChecked, StartPattern().Match(_attributes) is { Success: true } start ? StartOf(start.Groups["n"].Value) : StartOf(marker));
        _attributes = string.Empty;
        _continueItem = false;
        return true;
    }

    private static bool StartsBlock(string trimmed) =>
        ListMarker().IsMatch(trimmed) || DelimiterPattern().IsMatch(trimmed) || trimmed is "|===" || BlockAttributesPattern().IsMatch(trimmed);

    private readonly List<string> _markers = [];

    /// <summary>A marker seen for the first time inside a list opens a level; a known one returns to its level.</summary>
    private int LevelOf(string marker)
    {
        var kind = char.IsAsciiDigit(marker[0]) ? "1" : marker;
        if (!Lists.HasItems)
        {
            _markers.Clear();
        }

        var level = _markers.IndexOf(kind);
        if (level < 0)
        {
            _markers.Add(kind);
            return _markers.Count;
        }

        _markers.RemoveRange(level + 1, _markers.Count - level - 1);
        return level + 1;
    }

    private static int StartOf(string marker) =>
        int.TryParse(marker.TrimEnd('.'), NumberStyles.None, CultureInfo.InvariantCulture, out var start) ? start : 1;

    private bool TryReadSimpleBlock(string line, string trimmed)
    {
        if (trimmed is "'''" or "---" or "***" || trimmed.All(static c => c == '\''))
        {
            AddBlock(new ThematicBreakNode());
            return true;
        }

        if (BlockTitlePattern().Match(line) is { Success: true } title)
        {
            AddBlock(new ParagraphNode(Inlines(title.Groups["text"].Value)));
            return true;
        }

        if (BlockImagePattern().Match(trimmed) is { Success: true } image)
        {
            Emit([new ParagraphNode([CreateImage(image)])]);
            return true;
        }

        if (trimmed.StartsWith("> ", StringComparison.Ordinal))
        {
            ReadMarkdownQuote();
            return true;
        }

        return TryReadDescription(trimmed) || TryReadStyledParagraph(line);
    }

    private void ReadMarkdownQuote()
    {
        var quote = new List<string>();
        while (Index < Lines.Count && Lines[Index].Trim() is { Length: > 0 } text && text[0] == '>')
        {
            quote.Add(text[1..].Trim());
            Index++;
        }

        Emit([new BlockQuoteNode(ParseNested(quote))]);
    }

    private bool TryReadDescription(string trimmed)
    {
        var match = DescriptionPattern().Match(trimmed);
        if (!match.Success)
        {
            return false;
        }

        AddBlock(new ParagraphNode([new StrongNode(Inlines(match.Groups["term"].Value))]));
        if (match.Groups["text"].Length > 0)
        {
            AddParagraphLine(match.Groups["text"].Value);
        }

        return true;
    }

    /// <summary>Reads an indented literal paragraph, or one with a [source], [quote] or math style above it.</summary>
    private bool TryReadStyledParagraph(string line)
    {
        var style = _attributes.Split(',')[0].Trim().ToUpperInvariant();
        var isLiteral = line[0] == ' ' && !Lists.HasItems;
        if (!isLiteral && style is not ("SOURCE" or "LISTING" or "LITERAL" or "QUOTE" or "VERSE" or "STEM" or "LATEXMATH"))
        {
            _attributes = string.Empty;
            return false;
        }

        var body = new List<string>();
        while (Index < Lines.Count && !IsBlank(Lines[Index]))
        {
            body.Add(Lines[Index++]);
        }

        Emit(style switch
        {
            "QUOTE" or "VERSE" => [new BlockQuoteNode([new ParagraphNode(Inlines(string.Join(' ', body.Select(static l => l.Trim()))))])],
            "STEM" or "LATEXMATH" => [new ParagraphNode([new InlineMathNode(string.Join(' ', body).Trim())])],
            _ => [new CodeBlockNode(string.Join('\n', Dedent(body)), ReadLanguage())]
        });
        return true;
    }

    private TableNode ReadTable(List<string> body)
    {
        var filled = body.Where(static l => !IsBlank(l) && !l.TrimStart().StartsWith("//", StringComparison.Ordinal)).ToList();
        var columns = CountColumns(filled);
        var cells = SplitCells(string.Join('\n', filled));
        var rows = new List<string[]>();
        for (var i = 0; i < cells.Count; i += columns)
        {
            rows.Add(cells.Skip(i).Take(columns).ToArray());
        }

        var firstRowIsHeader = _attributes.Contains("header", StringComparison.OrdinalIgnoreCase) ||
            (!_attributes.Contains("noheader", StringComparison.OrdinalIgnoreCase) && body.Count > 1 && !IsBlank(body[0]) && IsBlank(body[1]));
        return TableFactory.Create(rows, firstRowIsHeader ? 1 : 0, Inlines);
    }

    private int CountColumns(List<string> body)
    {
        var match = ColumnsPattern().Match(_attributes);
        if (match.Success)
        {
            return Math.Max(1, match.Groups["cols"].Value.Trim('"').Split(',', ';').Sum(static c =>
                RepeatedColumnPattern().Match(c) is { Success: true } repeat ? int.Parse(repeat.Groups["n"].Value, CultureInfo.InvariantCulture) : 1));
        }

        return body.Count == 0 ? 1 : Math.Max(1, SplitCells(body[0]).Count);
    }

    private static List<string> SplitCells(string body)
    {
        var cells = new List<string>();
        var separators = CellSeparator().Matches(body);
        for (var i = 0; i < separators.Count; i++)
        {
            var start = separators[i].Index + separators[i].Length;
            var end = i + 1 < separators.Count ? separators[i + 1].Index : body.Length;
            var text = body[start..end].Replace("\\|", "|", StringComparison.Ordinal).ReplaceLineEndings(" ").Trim();
            var copies = separators[i].Groups["repeat"].Success ? int.Parse(separators[i].Groups["repeat"].Value, CultureInfo.InvariantCulture) : 1;
            cells.AddRange(Enumerable.Repeat(text, Math.Clamp(copies, 1, 100)));
            if (separators[i].Groups["span"].Success)
            {
                var span = int.Parse(separators[i].Groups["span"].Value, CultureInfo.InvariantCulture);
                cells.AddRange(Enumerable.Repeat(string.Empty, Math.Clamp(span - 1, 0, 100)));
            }
        }

        return cells;
    }

    private static ImageNode CreateImage(Match match) =>
        new(match.Groups["path"].Value, match.Groups["alt"].Value.Split(',')[0].Trim('"', ' '));

    protected override string Unescape(string text) => WebUtility.HtmlDecode(AttributeReferencePattern().Replace(text, ResolveAttribute));

    private string ResolveAttribute(Match match)
    {
        var name = match.Groups["name"].Value;
        return BuiltInAttributes.TryGetValue(name, out var builtIn) ? builtIn : Context.Properties.GetValueOrDefault(name, match.Value);
    }

    protected override void AppendMatch(Match match, List<InlineNode> output)
    {
        if (match.Groups["notename"].Success && Context.FindNamedNote(match.Groups["notename"].Value) is { } known)
        {
            output.Add(known);
        }
        else if (match.Groups["note"].Success)
        {
            var text = match.Groups["note"].Value.Replace("\\]", "]", StringComparison.Ordinal);
            output.Add(Context.AddInlineNote([new ParagraphNode(Inlines(text))], match.Groups["notename"].Value));
        }
        else if (match.Groups["math"].Success)
        {
            output.Add(new InlineMathNode(match.Groups["math"].Value.Trim('$').Replace("\\]", "]", StringComparison.Ordinal)));
        }
        else if (match.Groups["path"].Success)
        {
            output.Add(CreateImage(match));
        }
        else if (match.Groups["target"].Success)
        {
            var target = match.Groups["target"].Value.Replace("++", string.Empty, StringComparison.Ordinal);
            var label = match.Groups["label"].Value.TrimEnd('^');
            output.Add(new LinkNode(target, label.Length > 0 ? Inlines(label) : [new TextRunNode(target)]));
        }
        else if (match.Groups["id"].Success)
        {
            output.Add(new TextRunNode(match.Groups["idlabel"].Success ? match.Groups["idlabel"].Value : match.Groups["id"].Value));
        }
        else
        {
            AppendFormatting(match, output);
        }
    }

    private void AppendFormatting(Match match, List<InlineNode> output)
    {
        if (match.Groups["strong"].Success)
        {
            output.Add(new StrongNode(Inlines(match.Groups["strong"].Value)));
        }
        else if (match.Groups["em"].Success)
        {
            output.Add(new EmphasisNode(Inlines(match.Groups["em"].Value)));
        }
        else if (match.Groups["code"].Success)
        {
            output.Add(new CodeSpanNode(Unescape(match.Groups["code"].Value.Trim('+'))));
        }
        else if (match.Groups["plain"].Success)
        {
            output.AddRange(Inlines(match.Groups["plain"].Value));
        }
        else if (match.Groups["raw"].Success)
        {
            output.Add(new TextRunNode(match.Groups["raw"].Value));
        }
        else if (match.Groups["break"].Success)
        {
            output.Add(new LineBreakNode(isHard: true));
        }
    }

    [GeneratedRegex(@"^(?:(?:ifdef|ifndef|ifeval|endif)::.*\[.*\]|toc::\[\]|<<<)$")]
    private static partial Regex SilentMacroPattern();

    [GeneratedRegex(@"^(?<marks>={1,6}|#{1,6})\s+(?<text>\S.*)$")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"^(?<name>\p{Lu}[\w.'-]*(?: \p{L}[\w.'-]*){0,3})(?: <[^>]+>)?$")]
    private static partial Regex AuthorPattern();

    [GeneratedRegex(@"^(?:v\d[\w.]*,?.*|\d{4}-\d{2}-\d{2})$")]
    private static partial Regex RevisionPattern();

    [GeneratedRegex(@"^:(?<name>!?[\w-]+!?):(?:\s+(?<value>.*))?$")]
    private static partial Regex AttributeEntryPattern();

    [GeneratedRegex(@"^\[(?:\[[^\]]+\]|[\w#.%""'][^\]]*)?\]$")]
    private static partial Regex BlockAttributesPattern();

    [GeneratedRegex(@"^(?:-{4,}|\.{4,}|_{4,}|={4,}|\*{4,}|\+{4,}|/{4,}|--)$")]
    private static partial Regex DelimiterPattern();

    [GeneratedRegex(@"^(?<marker>\*{1,6}|-|\.{1,6}|\d{1,9}\.|<(?:\d+|\.)>)\s+(?=\S)")]
    private static partial Regex ListMarker();

    [GeneratedRegex(@"^\.(?<text>[^\s.].*)$")]
    private static partial Regex BlockTitlePattern();

    [GeneratedRegex(@"^image::(?<path>[^\[]+)\[(?<alt>[^\]]*)\]$")]
    private static partial Regex BlockImagePattern();

    [GeneratedRegex(@"^(?<term>[^:\s][^:]*?):{2,4}(?:\s+(?<text>.*))?$")]
    private static partial Regex DescriptionPattern();

    [GeneratedRegex(@"(?:^|,)\s*start=""?(?<n>\d{1,9})")]
    private static partial Regex StartPattern();

    [GeneratedRegex(@"cols=(?<cols>""[^""]*""|[^,]+)")]
    private static partial Regex ColumnsPattern();

    [GeneratedRegex(@"^\s*(?<n>\d{1,3})\*")]
    private static partial Regex RepeatedColumnPattern();

    [GeneratedRegex(@"(?<=^|\s)(?:(?<repeat>\d{1,3})\*|(?<span>\d{1,3})?(?:\.\d+)?\+)?(?:[<^>]?(?:\.[<^>])?)?[adehlmsv]?(?<!\\)\||(?<!\\)\|")]
    private static partial Regex CellSeparator();

    [GeneratedRegex(@"(?<!\\)\{(?<name>[\w-]+)\}")]
    private static partial Regex AttributeReferencePattern();

    [GeneratedRegex(
        @"footnote:(?<notename>[\w-]+)?\[(?<note>(?:\\\]|[^\]])+)?\]|(?:latexmath|asciimath|stem):\[(?<math>(?:\\\]|[^\]])+)\]|image:(?<path>[^\s:\[][^\[]*)\[(?<alt>[^\]]*)\]|link:(?<target>[^\[\]]+)\[(?<label>[^\]]*)\]|(?<target>(?:https?|ftp|irc|mailto):[^\s\[\]<>]+)\[(?<label>[^\]]*)\]|<<(?<id>[^,>]+)(?:,\s*(?<idlabel>[^>]+))?>>|\[\[[^\]]+\]\]|(?:kbd|btn|menu):[^\s\[]*\[(?<plain>[^\]]*)\]|pass:[a-z,]*\[(?<raw>[^\]]*)\]|\*\*(?<strong>.+?)\*\*|__(?<em>.+?)__|``(?<code>.+?)``|(?:\[[^\]\s]*\])?##(?<plain>.+?)##|(?<![\w*])\*(?<strong>\S|\S.*?\S)\*(?![\w*])|(?<![\w_])_(?<em>\S|\S.*?\S)_(?![\w_])|(?<![\w`])`(?<code>\S|\S.*?\S)`(?![\w`])|(?<!\w)(?:\[[^\]\s]*\])?#(?<plain>\S|\S.*?\S)#(?!\w)|\^(?<plain>\S+?)\^|~(?<plain>\S+?)~|\+\+\+(?<raw>.+?)\+\+\+|\+\+(?<raw>.+?)\+\+|(?<break> \+(?= |$))|(?<!\w)\+(?<raw>\S|\S.*?\S)\+(?!\w)")]
    private static partial Regex InlineTokens();
}