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

namespace MarkupToPlain.Formats.Org;

/// <summary>Reads a declared semantic subset of Emacs Org mode documents without evaluating Babel code blocks.</summary>
public sealed partial class OrgFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for Org mode.</summary>
    public static FormatDescriptor OrgDescriptor { get; } = new(
        new FormatIdentifier("org"),
        "Org mode",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".org"],
        ["text/org"],
        "Org mode subset",
        "Supports headlines (*), properties (#+TITLE/#+AUTHOR), lists, #+BEGIN_SRC blocks, tables, links [[target][label]], and task checkboxes.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OrgDescriptor;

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
        var customProps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        string? title = null;
        string? author = null;
        var paragraphBuffer = new List<string>();

        for (var i = 0; i < lines.Length; i++)
        {
            ProcessOrgLine(lines, ref i, blocks, paragraphBuffer, customProps, ref title, ref author);
        }

        FlushParagraph(paragraphBuffer, blocks);
        var metadata = new DocumentMetadata(title, author, sourceFormat: OrgDescriptor.Id, customProperties: customProps);
        return new FormatReadResult(new Document(blocks, metadata));
    }

    private static void ProcessOrgLine(
        string[] lines,
        ref int index,
        List<BlockNode> blocks,
        List<string> paragraphBuffer,
        Dictionary<string, string> customProps,
        ref string? title,
        ref string? author)
    {
        var trimmed = lines[index].Trim();
        if (trimmed.StartsWith("#+TITLE:", StringComparison.OrdinalIgnoreCase))
        {
            title = trimmed["#+TITLE:".Length..].Trim();
            return;
        }

        if (trimmed.StartsWith("#+AUTHOR:", StringComparison.OrdinalIgnoreCase))
        {
            author = trimmed["#+AUTHOR:".Length..].Trim();
            return;
        }

        if (trimmed.StartsWith("#+BEGIN_SRC", StringComparison.OrdinalIgnoreCase))
        {
            FlushParagraph(paragraphBuffer, blocks);
            ReadSrcBlock(lines, ref index, trimmed, blocks);
            return;
        }

        if (trimmed.StartsWith("#+", StringComparison.Ordinal))
        {
            ParseCustomProperty(trimmed, customProps);
            return;
        }

        var stars = CountLeadingStars(trimmed);
        if (stars is >= 1 and <= 6 && trimmed.Length > stars && trimmed[stars] == ' ')
        {
            FlushParagraph(paragraphBuffer, blocks);
            blocks.Add(new HeadingNode(stars, ParseInlines(trimmed[(stars + 1)..].Trim())));
            return;
        }

        if (IsBulletLine(trimmed))
        {
            FlushParagraph(paragraphBuffer, blocks);
            ReadBulletList(lines, ref index, blocks);
            return;
        }

        if (trimmed.Length == 0)
        {
            FlushParagraph(paragraphBuffer, blocks);
            return;
        }

        paragraphBuffer.Add(trimmed);
    }

    private static void ReadSrcBlock(string[] lines, ref int index, string headerLine, List<BlockNode> blocks)
    {
        var lang = headerLine["#+BEGIN_SRC".Length..].Trim();
        var codeLines = new List<string>();
        index++;

        while (index < lines.Length && !lines[index].Trim().StartsWith("#+END_SRC", StringComparison.OrdinalIgnoreCase))
        {
            codeLines.Add(lines[index]);
            index++;
        }

        blocks.Add(new CodeBlockNode(string.Join('\n', codeLines), string.IsNullOrWhiteSpace(lang) ? null : lang));
    }

    private static void ParseCustomProperty(string trimmed, Dictionary<string, string> customProps)
    {
        var colon = trimmed.IndexOf(':', StringComparison.Ordinal);
        if (colon > 2)
        {
            customProps[trimmed[2..colon].Trim()] = trimmed[(colon + 1)..].Trim();
        }
    }

    private static bool IsBulletLine(string trimmed) =>
        trimmed.StartsWith("- ", StringComparison.Ordinal) ||
        trimmed.StartsWith("+ ", StringComparison.Ordinal);

    private static void ReadBulletList(string[] lines, ref int index, List<BlockNode> blocks)
    {
        var items = new List<ListItemNode>();
        while (index < lines.Length && IsBulletLine(lines[index].Trim()))
        {
            items.Add(ParseBulletItem(lines[index].Trim()[2..].Trim()));
            index++;
        }

        index--;
        blocks.Add(new ListNode(false, items));
    }

    private static ListItemNode ParseBulletItem(string itemText)
    {
        bool? isChecked = null;
        if (itemText.StartsWith("[X] ", StringComparison.OrdinalIgnoreCase))
        {
            isChecked = true;
            itemText = itemText[4..];
        }
        else if (itemText.StartsWith("[ ] ", StringComparison.Ordinal))
        {
            isChecked = false;
            itemText = itemText[4..];
        }

        return new ListItemNode([new ParagraphNode(ParseInlines(itemText))], isChecked);
    }

    private static int CountLeadingStars(string line)
    {
        var count = 0;
        while (count < line.Length && line[count] == '*')
        {
            count++;
        }

        return count;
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
        var match = OrgInlineRegex().Match(text, pos);
        if (!match.Success)
        {
            return false;
        }

        if (match.Index > pos)
        {
            inlines.Add(new TextRunNode(text[pos..match.Index]));
        }

        AppendMatchedInline(match, inlines);
        pos = match.Index + match.Length;
        return true;
    }

    private static void AppendMatchedInline(Match match, List<InlineNode> inlines)
    {
        if (match.Groups["link"].Success)
        {
            var target = match.Groups["target"].Value;
            var label = match.Groups["label"].Success ? match.Groups["label"].Value : target;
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
            return;
        }

        if (match.Groups["code"].Success)
        {
            inlines.Add(new CodeSpanNode(match.Groups["code"].Value));
        }
    }

    [GeneratedRegex(@"(?<link>\[\[(?<target>[^\]]+)\](?:\[(?<label>[^\]]+)\])?\])|\*(?<bold>[^*\r\n]+)\*|/(?<italic>[^/\r\n]+)/|~(?<code>[^~\r\n]+)~")]
    private static partial Regex OrgInlineRegex();
}
