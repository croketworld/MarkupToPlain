using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Textile;

/// <summary>Reads a declared semantic subset of Textile markup.</summary>
public sealed partial class TextileFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for Textile.</summary>
    public static FormatDescriptor TextileDescriptor { get; } = new(
        new FormatIdentifier("textile"),
        "Textile",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".textile"],
        ["text/x-textile"],
        "Textile subset",
        "Supports h1..h6, bq., bc., bulleted/numbered lists, and \"label\":target links.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => TextileDescriptor;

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
            i = ProcessTextileLine(lines, i, buffer, blocks);
        }

        FlushParagraph(buffer, blocks);
        return new FormatReadResult(new Document(blocks, new DocumentMetadata(sourceFormat: TextileDescriptor.Id)));
    }

    private static int ProcessTextileLine(string[] lines, int index, List<string> buffer, List<BlockNode> blocks)
    {
        var trimmed = lines[index].Trim();
        var headingMatch = HeadingRegex().Match(trimmed);
        if (headingMatch.Success)
        {
            FlushParagraph(buffer, blocks);
            var level = int.Parse(headingMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            blocks.Add(new HeadingNode(level, ParseInlines(headingMatch.Groups[2].Value.Trim())));
            return index;
        }

        if (trimmed.StartsWith("bq. ", StringComparison.OrdinalIgnoreCase))
        {
            FlushParagraph(buffer, blocks);
            blocks.Add(new BlockQuoteNode([new ParagraphNode(ParseInlines(trimmed[4..].Trim()))]));
            return index;
        }

        if (trimmed.StartsWith("bc. ", StringComparison.OrdinalIgnoreCase))
        {
            FlushParagraph(buffer, blocks);
            blocks.Add(new CodeBlockNode(trimmed[4..]));
            return index;
        }

        if (trimmed.StartsWith("* ", StringComparison.Ordinal) || trimmed.StartsWith("# ", StringComparison.Ordinal))
        {
            FlushParagraph(buffer, blocks);
            return ReadTextileList(lines, index, trimmed.StartsWith("# ", StringComparison.Ordinal), blocks);
        }

        if (trimmed.Length == 0)
        {
            FlushParagraph(buffer, blocks);
            return index;
        }

        buffer.Add(trimmed);
        return index;
    }

    private static int ReadTextileList(string[] lines, int startIndex, bool ordered, List<BlockNode> blocks)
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
        var match = TextileInlineRegex().Match(text, pos);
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
        if (match.Groups["link"].Success)
        {
            inlines.Add(new LinkNode(match.Groups["target"].Value, [new TextRunNode(match.Groups["label"].Value)]));
            return;
        }

        if (match.Groups["bold"].Success)
        {
            inlines.Add(new StrongNode([new TextRunNode(match.Groups["bold"].Value)]));
            return;
        }

        if (match.Groups["em"].Success)
        {
            inlines.Add(new EmphasisNode([new TextRunNode(match.Groups["em"].Value)]));
            return;
        }

        if (match.Groups["code"].Success)
        {
            inlines.Add(new CodeSpanNode(match.Groups["code"].Value));
        }
    }

    [GeneratedRegex(@"^h([1-6])\.\s+(.+)$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"(?<link>""(?<label>[^""]+)""\s*:\s*(?<target>[^\s]+))|\*(?<bold>[^*\r\n]+)\*|_(?<em>[^_\r\n]+)_|@(?<code>[^@\r\n]+)@")]
    private static partial Regex TextileInlineRegex();
}
