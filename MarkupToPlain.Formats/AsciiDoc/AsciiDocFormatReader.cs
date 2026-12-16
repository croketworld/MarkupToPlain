using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.AsciiDoc;

/// <summary>Reads a declared semantic subset of AsciiDoc without executing extensions or external includes.</summary>
public sealed partial class AsciiDocFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for AsciiDoc.</summary>
    public static FormatDescriptor AsciiDocDescriptor { get; } = new(
        new FormatIdentifier("asciidoc"),
        "AsciiDoc",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".adoc", ".asciidoc", ".asc"],
        ["text/asciidoc"],
        "AsciiDoc subset",
        "Supports headings, attributes, paragraphs, lists, fenced blocks, quotes, tables, links, and inline styling. External include:: directives are ignored.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => AsciiDocDescriptor;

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
        var diagnostics = new List<Diagnostic>();
        var losses = new List<LossItem>();
        var customProps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        string? title = null;
        string? author = null;
        var paragraphBuffer = new List<string>();
        var includeIgnoredCount = 0;

        for (var i = 0; i < lines.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProcessAsciiDocLine(
                lines,
                ref i,
                options,
                blocks,
                paragraphBuffer,
                customProps,
                ref title,
                ref author,
                ref includeIgnoredCount);
        }

        FlushParagraph(paragraphBuffer, blocks);

        if (includeIgnoredCount > 0)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.ActiveContentIgnored,
                DiagnosticSeverity.Info,
                $"Ignored {includeIgnoredCount} external include:: directive(s) for security."));
            losses.Add(new LossItem("ExternalIncludes", "External include:: directives are not resolved.", includeIgnoredCount));
        }

        var metadata = new DocumentMetadata(title, author, sourceFormat: AsciiDocDescriptor.Id, customProperties: customProps);
        return new FormatReadResult(new Document(blocks, metadata), diagnostics, losses);
    }

    private static void ProcessAsciiDocLine(
        string[] lines,
        ref int index,
        ConversionOptions options,
        List<BlockNode> blocks,
        List<string> paragraphBuffer,
        Dictionary<string, string> customProps,
        ref string? title,
        ref string? author,
        ref int includeIgnoredCount)
    {
        var trimmed = lines[index].Trim();
        if (trimmed.StartsWith("include::", StringComparison.OrdinalIgnoreCase))
        {
            FlushParagraph(paragraphBuffer, blocks);
            includeIgnoredCount++;
            return;
        }

        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            FlushParagraph(paragraphBuffer, blocks);
            AddCommentIfRequested(trimmed, options, blocks);
            return;
        }

        if (trimmed.StartsWith(':', StringComparison.Ordinal) && trimmed.IndexOf(':', 1, StringComparison.Ordinal) is int secondColon and > 1)
        {
            FlushParagraph(paragraphBuffer, blocks);
            ParseAttributeEntry(trimmed, secondColon, customProps, ref author);
            return;
        }

        if (trimmed is "----" or "....")
        {
            FlushParagraph(paragraphBuffer, blocks);
            ReadFencedBlock(lines, ref index, trimmed, blocks);
            return;
        }

        if (trimmed == "|===")
        {
            FlushParagraph(paragraphBuffer, blocks);
            ReadAsciiDocTable(lines, ref index, blocks);
            return;
        }

        if (trimmed is "'''" or "---")
        {
            FlushParagraph(paragraphBuffer, blocks);
            blocks.Add(new ThematicBreakNode());
            return;
        }

        var headingLevel = CountLeadingEquals(trimmed);
        if (headingLevel is >= 1 and <= 6 && trimmed.Length > headingLevel && trimmed[headingLevel] == ' ')
        {
            FlushParagraph(paragraphBuffer, blocks);
            AddHeading(headingLevel, trimmed[(headingLevel + 1)..].Trim(), blocks, ref title);
            return;
        }

        if (trimmed.StartsWith("> ", StringComparison.Ordinal))
        {
            FlushParagraph(paragraphBuffer, blocks);
            ReadBlockQuote(lines, ref index, trimmed, blocks);
            return;
        }

        if (IsUnorderedItem(trimmed) || IsOrderedItem(trimmed))
        {
            FlushParagraph(paragraphBuffer, blocks);
            ReadAsciiDocList(lines, ref index, IsOrderedItem(trimmed), blocks);
            return;
        }

        if (trimmed.Length == 0)
        {
            FlushParagraph(paragraphBuffer, blocks);
            return;
        }

        paragraphBuffer.Add(trimmed);
    }

    private static void AddCommentIfRequested(string trimmed, ConversionOptions options, List<BlockNode> blocks)
    {
        if (options.IncludeComments && !trimmed.StartsWith("////", StringComparison.Ordinal))
        {
            blocks.Add(new UnknownNode("asciidoc", "comment", trimmed[2..].Trim()));
        }
    }

    private static void ParseAttributeEntry(
        string trimmed,
        int secondColon,
        Dictionary<string, string> customProps,
        ref string? author)
    {
        var key = trimmed[1..secondColon].Trim();
        var value = trimmed[(secondColon + 1)..].Trim();
        if (string.Equals(key, "author", StringComparison.OrdinalIgnoreCase))
        {
            author = value;
            return;
        }

        customProps[key] = value;
    }

    private static void ReadFencedBlock(string[] lines, ref int index, string fence, List<BlockNode> blocks)
    {
        var codeLines = new List<string>();
        index++;

        while (index < lines.Length && !string.Equals(lines[index].Trim(), fence, StringComparison.Ordinal))
        {
            codeLines.Add(lines[index]);
            index++;
        }

        blocks.Add(new CodeBlockNode(string.Join('\n', codeLines)));
    }

    private static void ReadAsciiDocTable(string[] lines, ref int index, List<BlockNode> blocks)
    {
        var rows = new List<TableRowNode>();
        index++;

        while (index < lines.Length && !string.Equals(lines[index].Trim(), "|===", StringComparison.Ordinal))
        {
            AddTableRowIfPresent(lines[index].Trim(), rows);
            index++;
        }

        if (rows.Count > 0)
        {
            blocks.Add(new TableNode(rows));
        }
    }

    private static void AddTableRowIfPresent(string rowText, List<TableRowNode> rows)
    {
        if (!rowText.StartsWith('|', StringComparison.Ordinal))
        {
            return;
        }

        var cellsRaw = rowText.Split('|', StringSplitOptions.RemoveEmptyEntries);
        var cells = new List<TableCellNode>(cellsRaw.Length);
        var isHeader = rows.Count == 0;

        for (var c = 0; c < cellsRaw.Length; c++)
        {
            cells.Add(new TableCellNode([new ParagraphNode(ParseInlines(cellsRaw[c].Trim()))], isHeader));
        }

        if (cells.Count > 0)
        {
            rows.Add(new TableRowNode(cells, isHeader));
        }
    }

    private static void AddHeading(int headingLevel, string headingText, List<BlockNode> blocks, ref string? title)
    {
        if (headingLevel == 1 && title is null)
        {
            title = headingText;
        }

        blocks.Add(new HeadingNode(headingLevel, ParseInlines(headingText)));
    }

    private static void ReadBlockQuote(string[] lines, ref int index, string firstLine, List<BlockNode> blocks)
    {
        List<string> quoteLines = [firstLine[2..].Trim()];
        while (index + 1 < lines.Length && lines[index + 1].Trim().StartsWith("> ", StringComparison.Ordinal))
        {
            index++;
            quoteLines.Add(lines[index].Trim()[2..].Trim());
        }

        blocks.Add(new BlockQuoteNode([new ParagraphNode(ParseInlines(string.Join(' ', quoteLines)))]));
    }

    private static void ReadAsciiDocList(string[] lines, ref int index, bool ordered, List<BlockNode> blocks)
    {
        var listItems = new List<ListItemNode>();
        while (index < lines.Length && MatchesListType(lines[index].Trim(), ordered))
        {
            listItems.Add(new ListItemNode([new ParagraphNode(ParseInlines(StripListMarker(lines[index].Trim())))]));
            index++;
        }

        index--;
        blocks.Add(new ListNode(ordered, listItems));
    }

    private static bool MatchesListType(string line, bool ordered) =>
        ordered ? IsOrderedItem(line) : IsUnorderedItem(line);

    private static int CountLeadingEquals(string line)
    {
        var count = 0;
        while (count < line.Length && line[count] == '=')
        {
            count++;
        }

        return count;
    }

    private static bool IsUnorderedItem(string line) =>
        (line.StartsWith("* ", StringComparison.Ordinal) || line.StartsWith("- ", StringComparison.Ordinal)) &&
        !line.StartsWith("** ", StringComparison.Ordinal);

    private static bool IsOrderedItem(string line) =>
        line.StartsWith(". ", StringComparison.Ordinal) ||
        OrderedPrefixRegex().IsMatch(line);

    private static string StripListMarker(string line)
    {
        if (line.StartsWith("* ", StringComparison.Ordinal) ||
            line.StartsWith("- ", StringComparison.Ordinal) ||
            line.StartsWith(". ", StringComparison.Ordinal))
        {
            return line[2..].Trim();
        }

        var match = OrderedPrefixRegex().Match(line);
        return match.Success ? line[match.Length..].Trim() : line;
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

        if (inlines.Count == 0 && text.Length > 0)
        {
            inlines.Add(new TextRunNode(text));
        }

        return inlines;
    }

    private static bool TryConsumeInlineMatch(string text, ref int pos, List<InlineNode> inlines)
    {
        var match = InlineTokenRegex().Match(text, pos);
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
            var target = match.Groups["ltarget"].Value;
            var label = match.Groups["llabel"].Value;
            inlines.Add(new LinkNode(target, [new TextRunNode(string.IsNullOrEmpty(label) ? target : label)]));
            return;
        }

        if (match.Groups["strong"].Success)
        {
            inlines.Add(new StrongNode([new TextRunNode(match.Groups["strong"].Value)]));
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

    [GeneratedRegex(@"^\d+\.\s+")]
    private static partial Regex OrderedPrefixRegex();

    [GeneratedRegex(
        @"(?<link>(?:link:)?(?<ltarget>https?://[^\s\[]+)\[(?<llabel>[^\]]*)\])|\*(?<strong>[^*\r\n]+)\*|_(?<em>[^_\r\n]+)_|`(?<code>[^`\r\n]+)`")]
    private static partial Regex InlineTokenRegex();
}
