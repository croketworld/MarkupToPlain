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

namespace MarkupToPlain.Formats.Textile;

/// <summary>Line-based Textile parser.</summary>
internal sealed partial class TextileParser(LineMarkupContext context, IReadOnlyList<string> lines) : LineMarkupParser(context, lines)
{
    protected override Regex InlinePattern => InlineTokens();

    protected override bool LineBreaksAreHard => true;

    protected override LineMarkupParser CreateNested(IReadOnlyList<string> lines) => new TextileParser(Context, lines);

    protected override string Unescape(string text) => WebUtility.HtmlDecode(text);

    protected override bool TryReadBlock(string line)
    {
        var trimmed = line.Trim();
        return (!InParagraph && (TryReadSignature(trimmed) || TryReadHtmlBlock(trimmed))) || TryReadListItem(line) || TryReadTable(trimmed);
    }

    private bool TryReadSignature(string trimmed)
    {
        var match = SignaturePattern().Match(trimmed);
        if (!match.Success)
        {
            return false;
        }

        var body = TakeBody(match.Groups["text"].Value, match.Groups["extended"].Success);
        var kind = match.Groups["kind"].Value.ToUpperInvariant();
        if (kind.StartsWith("FN", StringComparison.Ordinal))
        {
            FlushAll();
            Context.DefineNote(kind[2..], [new ParagraphNode(JoinLines(body))]);
            return true;
        }

        AddSignatureBlock(kind, match.Groups["attributes"].Value, body);
        return true;
    }

    private void AddSignatureBlock(string kind, string attributes, List<string> body)
    {
        switch (kind)
        {
            case "BQ":
                AddBlock(new BlockQuoteNode([new ParagraphNode(JoinLines(body))]));
                break;
            case "BC" or "PRE":
                AddBlock(new CodeBlockNode(string.Join('\n', body), LanguagePattern().Match(attributes).Groups["lang"].Value));
                break;
            case "NOTEXTILE" or "P":
                AddBlock(new ParagraphNode(JoinLines(body)));
                break;
            case "###":
                FlushAll();
                break;
            default:
                AddBlock(new HeadingNode(kind[1] - '0', JoinLines(body)));
                break;
        }
    }

    private List<string> TakeBody(string first, bool extended)
    {
        var body = new List<string> { first };
        Index++;
        while (Index < Lines.Count && (extended ? !SignaturePattern().IsMatch(Lines[Index]) : !IsBlank(Lines[Index])))
        {
            body.Add(Lines[Index++]);
        }

        while (body.Count > 1 && IsBlank(body[^1]))
        {
            body.RemoveAt(body.Count - 1);
        }

        return body;
    }

    private List<InlineNode> JoinLines(List<string> lines)
    {
        var output = new List<InlineNode>();
        foreach (var line in lines)
        {
            if (output.Count > 0)
            {
                output.Add(new LineBreakNode(isHard: true));
            }

            output.AddRange(Inlines(line.Trim()));
        }

        return output;
    }

    private bool TryReadHtmlBlock(string trimmed)
    {
        if (RulePattern().IsMatch(trimmed))
        {
            AddBlock(new ThematicBreakNode());
            return true;
        }

        if (!trimmed.StartsWith("<pre", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var code = new List<string>();
        while (Index < Lines.Count)
        {
            var line = Lines[Index++];
            code.Add(WebUtility.HtmlDecode(PreTagPattern().Replace(line, string.Empty)));
            if (line.Contains("</pre>", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }
        }

        AddBlock(new CodeBlockNode(string.Join('\n', code).Trim('\n')));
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
        Lists.Add(marker.Length, marker[^1] == '#', [new ParagraphNode(Inlines(line[match.Length..].Trim()))]);
        return true;
    }

    private bool TryReadTable(string trimmed)
    {
        if (InParagraph || !TableRowPattern().IsMatch(trimmed))
        {
            return false;
        }

        var rows = new List<TableRowNode>();
        while (Index < Lines.Count && TableRowPattern().Match(Lines[Index].Trim()) is { Success: true } row)
        {
            rows.Add(ReadRow(row.Groups["cells"].Value));
            Index++;
        }

        AddBlock(new TableNode(rows));
        return true;
    }

    private TableRowNode ReadRow(string text)
    {
        var cells = new List<TableCellNode>();
        foreach (var cell in text.Split('|'))
        {
            var format = CellFormatPattern().Match(cell);
            var isHeader = format.Value.Contains('_', StringComparison.Ordinal);
            var content = cell[format.Length..].Trim();
            var span = format.Groups["span"].Success ? int.Parse(format.Groups["span"].Value, CultureInfo.InvariantCulture) : 1;
            cells.Add(new TableCellNode(content.Length == 0 ? [] : [new ParagraphNode(Inlines(content))], isHeader, Math.Max(1, span)));
        }

        return new TableRowNode(cells, cells.All(static c => c.IsHeader));
    }

    protected override void AppendMatch(Match match, List<InlineNode> output)
    {
        if (match.Groups["target"].Success)
        {
            output.Add(new LinkNode(match.Groups["target"].Value, Inlines(LinkTitlePattern().Replace(match.Groups["label"].Value, string.Empty))));
        }
        else if (match.Groups["source"].Success)
        {
            output.Add(new ImageNode(match.Groups["source"].Value, match.Groups["alt"].Value));
        }
        else if (match.Groups["note"].Success)
        {
            output.Add(Context.ReferenceNote(match.Groups["note"].Value));
        }
        else if (match.Groups["code"].Success)
        {
            output.Add(new CodeSpanNode(WebUtility.HtmlDecode(match.Groups["code"].Value)));
        }
        else if (match.Groups["strong"].Success)
        {
            output.Add(new StrongNode(Inlines(match.Groups["strong"].Value)));
        }
        else if (match.Groups["em"].Success)
        {
            output.Add(new EmphasisNode(Inlines(match.Groups["em"].Value)));
        }
        else if (match.Groups["plain"].Success)
        {
            output.AddRange(Inlines(match.Groups["plain"].Value));
        }
        else if (match.Value.StartsWith("<br", StringComparison.OrdinalIgnoreCase))
        {
            output.Add(new LineBreakNode(isHard: true));
        }
    }

    [GeneratedRegex(@"^(?<kind>h[1-6]|p|bq|bc|pre|notextile|###|fn\d+)(?<attributes>(?:\([^)]*\)|\{[^}]*\}|\[[^\]]*\]|[<>=()]+)*)\.(?<extended>\.)?(?::\S+)?(?:\s+(?<text>.*))?$")]
    private static partial Regex SignaturePattern();

    [GeneratedRegex(@"\((?:language-)?(?<lang>[\w+#-]+)\)")]
    private static partial Regex LanguagePattern();

    [GeneratedRegex(@"^(?:<hr\s*/?>|-{4,})$", RegexOptions.IgnoreCase)]
    private static partial Regex RulePattern();

    [GeneratedRegex(@"</?(?:pre|code)[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex PreTagPattern();

    [GeneratedRegex(@"^\s*(?<marker>[*#]{1,8})(?:\([^)]*\)|\{[^}]*\})?\s+(?=\S)")]
    private static partial Regex ListMarker();

    [GeneratedRegex(@"^(?:[({<>=^~-][^|]*\.\s*)?\|(?<cells>.*)\|$")]
    private static partial Regex TableRowPattern();

    [GeneratedRegex(@"^(?=[^\s|])(?:_|\\(?<span>\d{1,3})|/\d+|[<>=^~]|\([^)]*\)|\{[^}]*\})*\.(?:\s|$)")]
    private static partial Regex CellFormatPattern();

    [GeneratedRegex(@"\s*\([^()]*\)$")]
    private static partial Regex LinkTitlePattern();

    [GeneratedRegex(
        @"""(?<label>[^""]+)"":(?<target>(?:https?://|mailto:|/|\#|\.)?[^\s<>""|]*[^\s<>""|.,;:!?)\]'])|!(?:[<>=]|\([^)]*\)|\{[^}]*\})*(?<source>[^\s!(|]+)(?:\((?<alt>[^)]*)\))?!|(?<=\S)\[(?<note>\d+)\]|<code>(?<code>.*?)</code>|(?<!\w)@(?<code>[^@]+)@(?!\w)|==(?<plain>.+?)==|\*\*(?<strong>.+?)\*\*|(?<![\w*])\*(?<strong>\S|\S.*?\S)\*(?![\w*])|__(?<em>.+?)__|(?<![\w_])_(?<em>\S|\S.*?\S)_(?![\w_])|(?<![\w%])%(?:\{[^}]*\}|\([^)]*\))?(?<plain>[^%]+)%(?!\w)|(?<![\w+])\+(?<plain>\S|\S.*?\S)\+(?![\w+])|\^(?<plain>\S+?)\^|(?<![\w~])~(?<plain>\S+?)~|<strong>(?<strong>.*?)</strong>|<em>(?<em>.*?)</em>|</?[A-Za-z][^>]*>")]
    private static partial Regex InlineTokens();
}