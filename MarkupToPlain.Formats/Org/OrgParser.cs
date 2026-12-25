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

namespace MarkupToPlain.Formats.Org;

/// <summary>Line-based Org mode parser.</summary>
internal sealed partial class OrgParser(LineMarkupContext context, IReadOnlyList<string> lines) : LineMarkupParser(context, lines)
{
    protected override Regex InlinePattern => InlineTokens();

    protected override LineMarkupParser CreateNested(IReadOnlyList<string> lines) => new OrgParser(Context, lines);

    protected override bool TryReadBlock(string line)
    {
        var trimmed = line.Trim();
        return TryReadKeyword(trimmed) ||
            TryReadHeading(line) ||
            TryReadDrawer(trimmed) ||
            TryReadComment(trimmed) ||
            TryReadFootnote(line) ||
            TryReadTable(trimmed) ||
            TryReadFixedWidth(trimmed) ||
            TryReadRule(trimmed) ||
            TryReadList(line);
    }

    private bool TryReadKeyword(string trimmed)
    {
        if (!trimmed.StartsWith("#+", StringComparison.Ordinal))
        {
            return false;
        }

        if (BeginPattern().Match(trimmed) is { Success: true } begin)
        {
            ReadBlock(begin.Groups["name"].Value, begin.Groups["args"].Value.Trim());
            return true;
        }

        var match = KeywordPattern().Match(trimmed);
        if (!match.Success)
        {
            return false;
        }

        FlushAll();
        StoreKeyword(match.Groups["name"].Value.ToUpperInvariant(), match.Groups["value"].Value.Trim());
        return true;
    }

    private void StoreKeyword(string name, string value)
    {
        switch (name)
        {
            case "TITLE":
                Context.Title = value;
                break;
            case "AUTHOR":
                Context.Author = value;
                break;
            case "LANGUAGE":
                Context.Language = value;
                break;
            case "INCLUDE":
                Context.IgnoredExternalContent++;
                break;
            case "CAPTION":
                AddBlock(new ParagraphNode(Inlines(value)));
                break;
            default:
                Context.Properties[name] = value;
                break;
        }
    }

    private void ReadBlock(string name, string arguments)
    {
        var body = TakeUntil(l => l.Trim().StartsWith(string.Concat("#+END_", name), StringComparison.OrdinalIgnoreCase));
        switch (name.ToUpperInvariant())
        {
            case "SRC":
                AddBlock(new CodeBlockNode(string.Join('\n', Dedent(body)), arguments.Split(' ')[0]));
                break;
            case "EXAMPLE":
                AddBlock(new CodeBlockNode(string.Join('\n', Dedent(body))));
                break;
            case "COMMENT" or "EXPORT" or "HTML" or "LATEX":
                break;
            case "QUOTE":
                AddBlock(new BlockQuoteNode(ParseNested(Dedent(body))));
                break;
            default:
                AddBlocks(ParseNested(Dedent(body)));
                break;
        }
    }

    private bool TryReadHeading(string line)
    {
        var match = HeadingPattern().Match(line);
        if (!match.Success)
        {
            return false;
        }

        AddBlock(new HeadingNode(Math.Min(match.Groups["stars"].Length, 6), Inlines(match.Groups["text"].Value.Trim())));
        return true;
    }

    private bool TryReadDrawer(string trimmed)
    {
        if (!DrawerPattern().IsMatch(trimmed))
        {
            return false;
        }

        var end = Index;
        while (end < Lines.Count && !Lines[end].Trim().Equals(":END:", StringComparison.OrdinalIgnoreCase))
        {
            end++;
        }

        if (end >= Lines.Count)
        {
            return false;
        }

        FlushAll();
        Index = end + 1;
        return true;
    }

    private bool TryReadComment(string trimmed)
    {
        if (trimmed != "#" && !trimmed.StartsWith("# ", StringComparison.Ordinal))
        {
            return false;
        }

        if (Context.Options.IncludeComments)
        {
            AddBlock(new UnknownNode("org", "comment", trimmed[1..].Trim()));
        }

        return true;
    }

    private bool TryReadFootnote(string line)
    {
        var match = FootnotePattern().Match(line);
        if (!match.Success)
        {
            return false;
        }

        FlushAll();
        var body = new List<string> { match.Groups["text"].Value };
        Index++;
        while (Index < Lines.Count && !IsBlank(Lines[Index]) && !FootnotePattern().IsMatch(Lines[Index]) && !HeadingPattern().IsMatch(Lines[Index]))
        {
            body.Add(Lines[Index++]);
        }

        Context.DefineNote(match.Groups["label"].Value, ParseNested(body));
        return true;
    }

    private bool TryReadTable(string trimmed)
    {
        if (trimmed[0] != '|')
        {
            return false;
        }

        var rows = new List<string[]>();
        var headerRows = 0;
        while (Index < Lines.Count && Lines[Index].Trim() is { Length: > 0 } row && row[0] == '|')
        {
            Index++;
            if (row.StartsWith("|-", StringComparison.Ordinal))
            {
                headerRows = headerRows == 0 ? rows.Count : headerRows;
                continue;
            }

            rows.Add(row[1..].TrimEnd('|').Split('|').Select(static c => c.Trim()).ToArray());
        }

        AddBlock(TableFactory.Create(rows, headerRows, Inlines));
        return true;
    }

    private bool TryReadFixedWidth(string trimmed)
    {
        if (trimmed != ":" && !trimmed.StartsWith(": ", StringComparison.Ordinal))
        {
            return false;
        }

        var code = new List<string>();
        while (Index < Lines.Count && Lines[Index].Trim() is { Length: > 0 } text && text[0] == ':' && (text.Length == 1 || text[1] == ' '))
        {
            code.Add(text.Length > 2 ? text[2..] : string.Empty);
            Index++;
        }

        AddBlock(new CodeBlockNode(string.Join('\n', code)));
        return true;
    }

    private bool TryReadRule(string trimmed)
    {
        if (trimmed.Length < 5 || trimmed.Any(static c => c != '-'))
        {
            return false;
        }

        AddBlock(new ThematicBreakNode());
        return true;
    }

    private bool TryReadList(string line)
    {
        if (!ListMarker().IsMatch(line))
        {
            return false;
        }

        ReadIndentedList(
            ListMarker(),
            static m => m.Groups["number"].Success
                ? (true, int.Parse(m.Groups["number"].Value, CultureInfo.InvariantCulture))
                : (false, 1),
            detectCheckbox: true);
        return true;
    }

    protected override void AppendMatch(Match match, List<InlineNode> output)
    {
        if (match.Groups["target"].Success)
        {
            AppendLink(match, output);
        }
        else if (match.Groups["inlinenote"].Success)
        {
            output.Add(Context.AddInlineNote([new ParagraphNode(Inlines(match.Groups["inlinenote"].Value.Trim()))]));
        }
        else if (match.Groups["note"].Success)
        {
            output.Add(Context.ReferenceNote(match.Groups["note"].Value));
        }
        else if (match.Groups["code"].Success)
        {
            output.Add(new CodeSpanNode(match.Groups["code"].Value));
        }
        else if (match.Groups["math"].Success)
        {
            output.Add(new InlineMathNode(match.Groups["math"].Value));
        }
        else if (match.Groups["break"].Success)
        {
            output.Add(new LineBreakNode(isHard: true));
        }
        else
        {
            AppendEmphasis(match, output);
        }
    }

    private void AppendEmphasis(Match match, List<InlineNode> output)
    {
        var content = Inlines(match.Groups["text"].Value);
        switch (match.Groups["mark"].Value)
        {
            case "*":
                output.Add(new StrongNode(content));
                break;
            case "/":
                output.Add(new EmphasisNode(content));
                break;
            default:
                output.AddRange(content);
                break;
        }
    }

    private void AppendLink(Match match, List<InlineNode> output)
    {
        var target = match.Groups["target"].Value;
        var path = target.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? target["file:".Length..] : target;
        var label = match.Groups["label"].Value;
        if (label.Length == 0 && ImagePathPattern().IsMatch(path))
        {
            output.Add(new ImageNode(path));
            return;
        }

        output.Add(new LinkNode(path, label.Length > 0 ? Inlines(label) : [new TextRunNode(path)]));
    }

    [GeneratedRegex(@"^#\+BEGIN_(?<name>\w+)(?<args>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex BeginPattern();

    [GeneratedRegex(@"^#\+(?<name>[\w-]+)(?:\[[^\]]*\])?:(?<value>.*)$")]
    private static partial Regex KeywordPattern();

    [GeneratedRegex(@"^(?<stars>\*+) +(?:\[#[A-Z]\] +)?(?<text>.*?)(?:\s+:[\w@#%:]+:)?\s*$")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"^:[\w-]+:$")]
    private static partial Regex DrawerPattern();

    [GeneratedRegex(@"^\[fn:(?<label>[\w-]+)\]\s*(?<text>.*)$")]
    private static partial Regex FootnotePattern();

    [GeneratedRegex(@"^(?: *[-+]| +\*| *(?<number>\d{1,9})[.)]) +(?=\S)")]
    private static partial Regex ListMarker();

    [GeneratedRegex(@"\.(?:png|jpe?g|gif|svg|webp|bmp|tiff?)$", RegexOptions.IgnoreCase)]
    private static partial Regex ImagePathPattern();

    [GeneratedRegex(
        @"\[\[(?<target>[^\]]+)\](?:\[(?<label>[^\]]+)\])?\]|\[fn:[\w-]*:(?<inlinenote>[^\]]+)\]|\[fn:(?<note>[\w-]+)\]|\\\((?<math>.+?)\\\)|\\\[(?<math>.+?)\\\]|(?<break>\\\\\s*$)|(?<![\w\\])[=](?<code>\S|\S.*?\S)[=](?!\w)|(?<![\w\\])~(?<code>\S|\S.*?\S)~(?!\w)|(?<![\w\\*/_+])(?<mark>[*/_+])(?<text>[^\s*/_+]|[^\s*/_+].*?\S)\k<mark>(?![\w*/_+])")]
    private static partial Regex InlineTokens();
}