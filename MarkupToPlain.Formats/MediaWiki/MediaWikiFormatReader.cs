using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.MediaWiki;

/// <summary>Reads a declared semantic subset of MediaWiki wikitext.</summary>
public sealed partial class MediaWikiFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for MediaWiki wikitext.</summary>
    public static FormatDescriptor MediaWikiDescriptor { get; } = new(
        new FormatIdentifier("mediawiki"),
        "MediaWiki",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".wiki", ".mediawiki"],
        ["text/x-mediawiki"],
        "MediaWiki wikitext subset",
        "Supports section headings (=..======), bulleted/numbered lists, '''bold''', ''italic'', and [[page|label]] / [url label] links.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => MediaWikiDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var text = await FormatInputTextReader.ReadTextAsync(input, options, cancellationToken).ConfigureAwait(false);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var blocks = new List<BlockNode>();
        var buffer = new List<string>();

        for (var i = 0; i < lines.Length; i++)
        {
            i = ProcessWikiLine(lines, i, buffer, blocks);
        }

        FlushParagraph(buffer, blocks);
        return new FormatReadResult(new Document(blocks, new DocumentMetadata(sourceFormat: MediaWikiDescriptor.Id)));
    }

    private static int ProcessWikiLine(string[] lines, int index, List<string> buffer, List<BlockNode> blocks)
    {
        var trimmed = lines[index].Trim();
        var heading = HeadingRegex().Match(trimmed);
        if (heading.Success)
        {
            FlushParagraph(buffer, blocks);
            var level = Math.Clamp(heading.Groups[1].Value.Length, 1, 6);
            blocks.Add(new HeadingNode(level, ParseInlines(heading.Groups[2].Value.Trim())));
            return index;
        }

        if (trimmed.StartsWith("* ", StringComparison.Ordinal) || trimmed.StartsWith("# ", StringComparison.Ordinal))
        {
            FlushParagraph(buffer, blocks);
            return ReadWikiList(lines, index, trimmed.StartsWith("# ", StringComparison.Ordinal), blocks);
        }

        if (trimmed == "----")
        {
            FlushParagraph(buffer, blocks);
            blocks.Add(new ThematicBreakNode());
            return index;
        }

        if (trimmed.Length == 0)
        {
            FlushParagraph(buffer, blocks);
            return index;
        }

        buffer.Add(trimmed);
        return index;
    }

    private static int ReadWikiList(string[] lines, int startIndex, bool ordered, List<BlockNode> blocks)
    {
        var prefix = ordered ? "# " : "* ";
        var items = new List<ListItemNode>();
        var i = startIndex;

        while (i < lines.Length && lines[i].Trim().StartsWith(prefix, StringComparison.Ordinal))
        {
            items.Add(new ListItemNode([new ParagraphNode(ParseInlines(lines[i].Trim()[2..].Trim()))]));
            i++;
        }

        blocks.Add(new ListNode(ordered, items));
        return i - 1;
    }

    private static void FlushParagraph(List<string> buffer, List<BlockNode> blocks)
    {
        if (buffer.Count == 0)
        {
            return;
        }

        blocks.Add(new ParagraphNode(ParseInlines(string.Join(' ', buffer))));
        buffer.Clear();
    }

    private static List<InlineNode> ParseInlines(string text)
    {
        var inlines = new List<InlineNode>();
        var pos = 0;

        while (pos < text.Length && TryConsumeInlineMatch(text, ref pos, inlines))
        {
        }

        if (pos < text.Length)
        {
            inlines.Add(new TextRunNode(text[pos..]));
        }

        return inlines;
    }

    private static bool TryConsumeInlineMatch(string text, ref int pos, List<InlineNode> inlines)
    {
        var match = WikiInlineRegex().Match(text, pos);
        if (!match.Success)
        {
            return false;
        }

        AppendPrecedingPlainText(inlines, text, pos, match.Index);
        AppendMatchedInline(inlines, match);
        pos = match.Index + match.Length;
        return true;
    }

    private static void AppendPrecedingPlainText(List<InlineNode> inlines, string text, int start, int end)
    {
        if (end > start)
        {
            inlines.Add(new TextRunNode(text[start..end]));
        }
    }

    private static void AppendMatchedInline(List<InlineNode> inlines, Match match)
    {
        if (match.Groups["wikilink"].Success)
        {
            var target = match.Groups["wtarget"].Value;
            var label = match.Groups["wlabel"].Success ? match.Groups["wlabel"].Value : target;
            inlines.Add(new LinkNode(target, [new TextRunNode(label)]));
            return;
        }

        if (match.Groups["extlink"].Success)
        {
            var target = match.Groups["etarget"].Value;
            var label = match.Groups["elabel"].Success ? match.Groups["elabel"].Value : target;
            inlines.Add(new LinkNode(target, [new TextRunNode(label)]));
            return;
        }

        if (match.Groups["bold"].Success)
        {
            inlines.Add(new StrongNode([new TextRunNode(match.Groups["bold"].Value)]));
            return;
        }

        if (match.Groups["italic"].Success)
        {
            inlines.Add(new EmphasisNode([new TextRunNode(match.Groups["italic"].Value)]));
        }
    }

    [GeneratedRegex(@"^(={1,6})\s*(.+?)\s*\1$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"(?<wikilink>\[\[(?<wtarget>[^\]|]+)(?:\|(?<wlabel>[^\]]+))?\]\])|(?<extlink>\[(?<etarget>https?://[^\s\]]+)(?:\s+(?<elabel>[^\]]+))?\])|'''(?<bold>[^']+)'''|''(?<italic>[^']+)''")]
    private static partial Regex WikiInlineRegex();
}
