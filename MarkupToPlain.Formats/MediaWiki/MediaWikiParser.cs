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
using System.Net;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.MediaWiki;

/// <summary>Line-based MediaWiki parser.</summary>
internal sealed partial class MediaWikiParser(LineMarkupContext context, IReadOnlyList<string> lines) : LineMarkupParser(context, lines)
{
    protected override Regex InlinePattern => InlineTokens();

    protected override LineMarkupParser CreateNested(IReadOnlyList<string> lines) => new MediaWikiParser(Context, lines);

    protected override string Unescape(string text) => WebUtility.HtmlDecode(text);

    /// <summary>Removes comments and templates and puts block tags on lines of their own.</summary>
    public static string Prepare(string text, LineMarkupContext context)
    {
        var clean = CommentPattern().Replace(text, string.Empty);
        clean = RemoveTemplates(clean, context);
        return BlockTagPattern().Replace(clean, static m => string.Concat("\n", m.Value, "\n"));
    }

    private static string RemoveTemplates(string text, LineMarkupContext context)
    {
        var output = new StringBuilder(text.Length);
        var depth = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var pair = i + 1 < text.Length ? text.AsSpan(i, 2) : default;
            if (pair.SequenceEqual("{{"))
            {
                context.UnknownCommands += depth == 0 ? 1 : 0;
                depth++;
                i++;
            }
            else if (depth > 0 && pair.SequenceEqual("}}"))
            {
                depth--;
                i++;
            }
            else if (depth == 0)
            {
                output.Append(text[i]);
            }
        }

        return depth == 0 ? output.ToString() : text;
    }

    protected override bool TryReadBlock(string line)
    {
        var trimmed = line.Trim();
        return TryReadHeading(trimmed) ||
            TryReadTag(trimmed) ||
            TryReadListItem(line) ||
            TryReadTable(trimmed) ||
            TryReadSimpleLine(line, trimmed);
    }

    private bool TryReadHeading(string trimmed)
    {
        var match = HeadingPattern().Match(trimmed);
        if (!match.Success)
        {
            return false;
        }

        AddBlock(new HeadingNode(match.Groups["marks"].Length, Inlines(match.Groups["text"].Value)));
        return true;
    }

    private bool TryReadTag(string trimmed)
    {
        var match = OpeningTagPattern().Match(trimmed);
        if (!match.Success)
        {
            return false;
        }

        var name = match.Groups["name"].Value.ToUpperInvariant();
        var body = TakeUntil(l => l.Trim().Equals(string.Concat("</", name, ">"), StringComparison.OrdinalIgnoreCase));
        switch (name)
        {
            case "BLOCKQUOTE":
                AddBlock(new BlockQuoteNode(ParseNested(body)));
                break;
            case "GALLERY":
                FlushAll();
                break;
            default:
                AddBlock(new CodeBlockNode(WebUtility.HtmlDecode(string.Join('\n', body).Trim('\n')), LanguagePattern().Match(trimmed).Groups["lang"].Value));
                break;
        }

        return true;
    }

    private bool TryReadListItem(string line)
    {
        var match = ListMarker().Match(line);
        if (!match.Success)
        {
            return false;
        }

        FlushParagraph();
        var marker = match.Groups["marker"].Value;
        var text = Inlines(line[match.Length..].Trim());
        if (marker[^1] == ';')
        {
            AddBlock(new ParagraphNode([new StrongNode(text)]));
        }
        else if (marker[^1] == ':')
        {
            AddIndented(marker, text);
        }
        else
        {
            Lists.Add(marker.Length, marker[^1] == '#', [new ParagraphNode(text)]);
        }

        return true;
    }

    private void AddIndented(string marker, List<InlineNode> text)
    {
        if (marker.Length > 1 && Lists.HasItems)
        {
            Lists.AppendToLast([new ParagraphNode(text)]);
            return;
        }

        AddBlock(new ParagraphNode(text));
    }

    private bool TryReadTable(string trimmed)
    {
        if (!trimmed.StartsWith("{|", StringComparison.Ordinal))
        {
            return false;
        }

        FlushAll();
        var rows = new List<List<(bool IsHeader, List<string> Lines)>>();
        string? caption = null;
        foreach (var line in TakeTable())
        {
            var text = line.Trim();
            if (text.StartsWith("|+", StringComparison.Ordinal))
            {
                caption = StripCellAttributes(text[2..]);
            }
            else if (text.StartsWith("|-", StringComparison.Ordinal))
            {
                rows.Add([]);
            }
            else if (text.Length > 0 && text[0] is '|' or '!')
            {
                AddCells(text, rows);
            }
            else if (rows.Count > 0 && rows[^1].Count > 0)
            {
                rows[^1][^1].Lines.Add(line);
            }
        }

        AddBlock(new TableNode(rows.Where(static r => r.Count > 0).Select(CreateRow).ToArray(), caption));
        return true;
    }

    private List<string> TakeTable()
    {
        var body = new List<string>();
        var depth = 1;
        Index++;
        while (Index < Lines.Count)
        {
            var text = Lines[Index].Trim();
            depth += text.StartsWith("{|", StringComparison.Ordinal) ? 1 : text.StartsWith("|}", StringComparison.Ordinal) ? -1 : 0;
            Index++;
            if (depth == 0)
            {
                break;
            }

            body.Add(Lines[Index - 1]);
        }

        return body;
    }

    private static void AddCells(string text, List<List<(bool IsHeader, List<string> Lines)>> rows)
    {
        if (rows.Count == 0)
        {
            rows.Add([]);
        }

        var isHeader = text[0] == '!';
        foreach (var cell in CellSeparator(isHeader).Split(text[1..]))
        {
            rows[^1].Add((isHeader, [StripCellAttributes(cell)]));
        }
    }

    private static Regex CellSeparator(bool isHeader) => isHeader ? HeaderSeparator() : DataSeparator();

    private static string StripCellAttributes(string cell) => CellAttributesPattern().Replace(cell, string.Empty).Trim();

    private TableRowNode CreateRow(List<(bool IsHeader, List<string> Lines)> cells) =>
        new(cells.Select(c => new TableCellNode(ParseNested(c.Lines), c.IsHeader)).ToArray(), cells.All(static c => c.IsHeader));

    private bool TryReadSimpleLine(string line, string trimmed)
    {
        if (RulePattern().IsMatch(trimmed))
        {
            AddBlock(new ThematicBreakNode());
            return true;
        }

        if (SilentLinePattern().IsMatch(trimmed))
        {
            FlushParagraph();
            return true;
        }

        if (line[0] != ' ' || InParagraph)
        {
            return false;
        }

        var code = new List<string>();
        while (Index < Lines.Count && Lines[Index].StartsWith(' ', StringComparison.Ordinal) && !IsBlank(Lines[Index]))
        {
            code.Add(Lines[Index++][1..]);
        }

        AddBlock(new CodeBlockNode(string.Join('\n', code)));
        return true;
    }

    protected override void AppendMatch(Match match, List<InlineNode> output)
    {
        if (match.Groups["note"].Success)
        {
            AddNote(match, output);
        }
        else if (match.Groups["noteref"].Success)
        {
            output.Add(Context.ReferenceNote(match.Groups["noteref"].Value));
        }
        else if (match.Groups["wtarget"].Success)
        {
            AppendWikiLink(match.Groups["wtarget"].Value.Trim(), match.Groups["wlabel"].Value, output);
        }
        else if (match.Groups["etarget"].Success)
        {
            var target = match.Groups["etarget"].Value;
            output.Add(new LinkNode(target, match.Groups["elabel"].Success ? Inlines(match.Groups["elabel"].Value) : [new TextRunNode(target)]));
        }
        else if (match.Groups["bolditalic"].Success)
        {
            output.Add(new StrongNode([new EmphasisNode(Inlines(match.Groups["bolditalic"].Value))]));
        }
        else if (match.Groups["bold"].Success)
        {
            output.Add(new StrongNode(Inlines(match.Groups["bold"].Value)));
        }
        else if (match.Groups["italic"].Success)
        {
            output.Add(new EmphasisNode(Inlines(match.Groups["italic"].Value)));
        }
        else
        {
            AppendTag(match, output);
        }
    }

    private static void AppendTag(Match match, List<InlineNode> output)
    {
        if (match.Groups["code"].Success)
        {
            output.Add(new CodeSpanNode(WebUtility.HtmlDecode(match.Groups["code"].Value)));
        }
        else if (match.Groups["math"].Success)
        {
            output.Add(new InlineMathNode(WebUtility.HtmlDecode(match.Groups["math"].Value)));
        }
        else if (match.Groups["raw"].Success)
        {
            output.Add(new TextRunNode(WebUtility.HtmlDecode(match.Groups["raw"].Value)));
        }
        else if (match.Value.StartsWith("<br", StringComparison.OrdinalIgnoreCase))
        {
            output.Add(new LineBreakNode(isHard: true));
        }
    }

    private void AddNote(Match match, List<InlineNode> output)
    {
        List<BlockNode> blocks = [new ParagraphNode(Inlines(match.Groups["note"].Value.Trim()))];
        if (match.Groups["notename"].Success)
        {
            var name = match.Groups["notename"].Value;
            Context.DefineNote(name, blocks);
            output.Add(NoteReference.Create(name));
            return;
        }

        output.Add(Context.AddInlineNote(blocks));
    }

    private void AppendWikiLink(string target, string label, List<InlineNode> output)
    {
        if (CategoryPattern().IsMatch(target))
        {
            return;
        }

        if (FilePattern().Match(target) is { Success: true } file)
        {
            var caption = label.Split('|')[^1];
            output.Add(new ImageNode(file.Groups["name"].Value, ImageOptionPattern().IsMatch(caption) ? null : caption));
            return;
        }

        var name = target.TrimStart(':');
        output.Add(new LinkNode(name, label.Length > 0 ? Inlines(label) : [new TextRunNode(name)]));
    }

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"</?(?:blockquote|syntaxhighlight|source|pre|gallery)(?:\s[^>]*)?>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockTagPattern();

    [GeneratedRegex(@"^<(?<name>blockquote|syntaxhighlight|source|pre|gallery)(?:\s[^>]*)?>$", RegexOptions.IgnoreCase)]
    private static partial Regex OpeningTagPattern();

    [GeneratedRegex(@"lang=""?(?<lang>[\w+#-]+)")]
    private static partial Regex LanguagePattern();

    [GeneratedRegex(@"^(?<marks>={1,6})\s*(?<text>.+?)\s*\k<marks>$")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"^(?<marker>[*#:;]+)\s*(?=\S)")]
    private static partial Regex ListMarker();

    [GeneratedRegex(@"^-{4,}$")]
    private static partial Regex RulePattern();

    [GeneratedRegex(@"^(?:__\w+__|<references\s*/>|</?references\s*>|</blockquote>|<span id=""[^""]*""></span>)$", RegexOptions.IgnoreCase)]
    private static partial Regex SilentLinePattern();

    [GeneratedRegex(@"\|\||!!")]
    private static partial Regex HeaderSeparator();

    [GeneratedRegex(@"\|\|")]
    private static partial Regex DataSeparator();

    [GeneratedRegex(@"^\s*(?:[\w-]+\s*=\s*(?:""[^""]*""|'[^']*'|[^\s|""]+)\s*)+\|(?!\|)")]
    private static partial Regex CellAttributesPattern();

    [GeneratedRegex(@"^(?:category|categoría|categoria):", RegexOptions.IgnoreCase)]
    private static partial Regex CategoryPattern();

    [GeneratedRegex(@"^(?:file|image|archivo|imagen):(?<name>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex FilePattern();

    [GeneratedRegex(@"^(?:|thumb|thumbnail|frame|frameless|border|left|right|center|none|miniatura|\d*x?\d+px|upright.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex ImageOptionPattern();

    [GeneratedRegex(
        @"<ref(?:\s+name\s*=\s*""?(?<notename>[^"">/]+)""?[^>/]*)?\s*>(?<note>.*?)</ref>|<ref\s+name\s*=\s*""?(?<noteref>[^"">/]+?)""?\s*/>|\[\[(?<wtarget>[^\]|]+)(?:\|(?<wlabel>(?:\[\[[^\]]*\]\]|[^\]])*))?\]\]|\[(?<etarget>(?:https?:|ftp:|mailto:)?(?://)?[^\s\]\[]*[/:@][^\s\]\[]*)(?:\s+(?<elabel>[^\]]+))?\]|'''''(?<bolditalic>.+?)'''''|'''(?<bold>.+?)'''(?!')|''(?<italic>.+?)''(?!')|<(?:code|tt|kbd|samp)>(?<code>.*?)</(?:code|tt|kbd|samp)>|<math[^>]*>(?<math>.*?)</math>|<nowiki>(?<raw>.*?)</nowiki>|</?[A-Za-z][^<>]*>",
        RegexOptions.IgnoreCase)]
    private static partial Regex InlineTokens();
}
