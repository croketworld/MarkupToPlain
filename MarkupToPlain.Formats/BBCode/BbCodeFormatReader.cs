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

namespace MarkupToPlain.Formats.BBCode;

/// <summary>Reads a declared semantic subset of forum BBCode.</summary>
public sealed partial class BbCodeFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for BBCode.</summary>
    public static FormatDescriptor BbCodeDescriptor { get; } = new(
        new FormatIdentifier("bbcode"),
        "BBCode",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".bbcode", ".bbc"],
        ["text/x-bbcode"],
        "BBCode subset",
        "Supports [b], [i], [code], [quote], [list][*], [url], and [img] tags.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => BbCodeDescriptor;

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
        var normalized = text.ReplaceLineEndings("\n");
        var blocks = new List<BlockNode>();

        var pos = 0;
        while (pos < normalized.Length && TryConsumeBlockMatch(normalized, ref pos, blocks))
        {
        }

        if (pos < normalized.Length)
        {
            AddParagraphs(normalized[pos..], blocks);
        }

        return new FormatReadResult(new Document(blocks, new DocumentMetadata(sourceFormat: BbCodeDescriptor.Id)));
    }

    private static bool TryConsumeBlockMatch(string normalized, ref int pos, List<BlockNode> blocks)
    {
        var match = BlockTagRegex().Match(normalized, pos);
        if (!match.Success)
        {
            return false;
        }

        if (match.Index > pos)
        {
            AddParagraphs(normalized[pos..match.Index], blocks);
        }

        ProcessBlockMatch(match, blocks);
        pos = match.Index + match.Length;
        return true;
    }

    private static void ProcessBlockMatch(Match match, List<BlockNode> blocks)
    {
        if (match.Groups["quote"].Success)
        {
            blocks.Add(new BlockQuoteNode([new ParagraphNode(ParseInlines(match.Groups["qbody"].Value.Trim()))]));
            return;
        }

        if (match.Groups["code"].Success)
        {
            blocks.Add(new CodeBlockNode(match.Groups["cbody"].Value.Trim('\n', '\r')));
            return;
        }

        if (match.Groups["list"].Success)
        {
            ParseBbCodeList(match, blocks);
        }
    }

    private static void ParseBbCodeList(Match match, List<BlockNode> blocks)
    {
        var body = match.Groups["lbody"].Value;
        var ordered = match.Groups["lopt"].Success;
        var items = new List<ListItemNode>();
        var parts = body.Split("[*]", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        for (var i = 0; i < parts.Length; i++)
        {
            AddListItemIfNotBlank(parts[i], items);
        }

        if (items.Count > 0)
        {
            blocks.Add(new ListNode(ordered, items));
        }
    }

    private static void AddListItemIfNotBlank(string itemText, List<ListItemNode> items)
    {
        if (string.IsNullOrWhiteSpace(itemText))
        {
            return;
        }

        items.Add(new ListItemNode([new ParagraphNode(ParseInlines(itemText))]));
    }

    private static void AddParagraphs(string segment, List<BlockNode> blocks)
    {
        var paragraphs = segment.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = 0; i < paragraphs.Length; i++)
        {
            AddParagraphIfNotBlank(paragraphs[i], blocks);
        }
    }

    private static void AddParagraphIfNotBlank(string paragraph, List<BlockNode> blocks)
    {
        if (string.IsNullOrWhiteSpace(paragraph))
        {
            return;
        }

        blocks.Add(new ParagraphNode(ParseInlines(paragraph)));
    }

    private static List<InlineNode> ParseInlines(string text)
    {
        var cleaned = UnknownTagRegex().Replace(text, m =>
            m.Groups[1].Value.ToUpperInvariant() is "B" or "I" or "URL" or "IMG" or "CODE" ? m.Value : string.Empty);

        var inlines = new List<InlineNode>();
        var pos = 0;

        while (pos < cleaned.Length && TryConsumeInlineMatch(cleaned, ref pos, inlines))
        {
        }

        if (pos < cleaned.Length)
        {
            inlines.Add(new TextRunNode(cleaned[pos..]));
        }

        return inlines;
    }

    private static bool TryConsumeInlineMatch(string cleaned, ref int pos, List<InlineNode> inlines)
    {
        var match = InlineTagRegex().Match(cleaned, pos);
        if (!match.Success)
        {
            return false;
        }

        if (match.Index > pos)
        {
            inlines.Add(new TextRunNode(cleaned[pos..match.Index]));
        }

        AppendMatchedInline(match, inlines);
        pos = match.Index + match.Length;
        return true;
    }

    private static void AppendMatchedInline(Match match, List<InlineNode> inlines)
    {
        if (match.Groups["b"].Success)
        {
            inlines.Add(new StrongNode([new TextRunNode(match.Groups["b"].Value)]));
            return;
        }

        if (match.Groups["i"].Success)
        {
            inlines.Add(new EmphasisNode([new TextRunNode(match.Groups["i"].Value)]));
            return;
        }

        if (match.Groups["code"].Success)
        {
            inlines.Add(new CodeSpanNode(match.Groups["code"].Value));
            return;
        }

        if (match.Groups["url"].Success)
        {
            var target = match.Groups["uattr"].Success ? match.Groups["uattr"].Value : match.Groups["ulabel"].Value;
            var label = match.Groups["ulabel"].Value;
            inlines.Add(new LinkNode(target, [new TextRunNode(label)]));
            return;
        }

        if (match.Groups["img"].Success)
        {
            inlines.Add(new ImageNode(match.Groups["img"].Value));
        }
    }

    [GeneratedRegex(
        @"(?<quote>\[quote(?:=[^\]]+)?\](?<qbody>.*?)\[/quote\])|(?<code>\[code(?:=[^\]]+)?\](?<cbody>.*?)\[/code\])|(?<list>\[list(?<lopt>=[^\]]+)?\](?<lbody>.*?)\[/list\])",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex BlockTagRegex();

    [GeneratedRegex(
        @"\[b\](?<b>.*?)\[/b\]|\[i\](?<i>.*?)\[/i\]|\[code\](?<code>.*?)\[/code\]|(?<url>\[url(?:=(?<uattr>[^\]]+))?\](?<ulabel>.*?)\[/url\])|\[img\](?<img>.*?)\[/img\]",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex InlineTagRegex();

    [GeneratedRegex(@"\[/?([a-zA-Z]+)(?:=[^\]]*)?\]")]
    private static partial Regex UnknownTagRegex();
}
