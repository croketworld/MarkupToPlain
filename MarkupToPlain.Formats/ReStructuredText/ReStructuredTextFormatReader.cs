using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.ReStructuredText;

/// <summary>Reads a semantic subset of reStructuredText without executing directives or file includes.</summary>
public sealed partial class ReStructuredTextFormatReader : IFormatReader
{
    private const string SectionCharacters = "=-~^\"`#*+_";

    /// <summary>Gets the canonical descriptor for reStructuredText.</summary>
    public static FormatDescriptor RstDescriptor { get; } = new(
        new FormatIdentifier("rst"),
        "reStructuredText",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".rst", ".rest"],
        ["text/x-rst"],
        "reStructuredText subset",
        "Supports underlined/overlined headings, paragraphs, lists, code-block directives, admonitions, and basic inline markup. External include/raw directives are ignored.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => RstDescriptor;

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
        var underlineStack = new List<char>();
        var paragraphBuffer = new List<string>();
        var ignoredDirectives = 0;
        string? title = null;

        for (var i = 0; i < lines.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProcessRstLine(lines, ref i, options, blocks, underlineStack, paragraphBuffer, ref ignoredDirectives, ref title);
        }

        FlushParagraph(paragraphBuffer, blocks);

        if (ignoredDirectives > 0)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.ActiveContentIgnored,
                DiagnosticSeverity.Info,
                $"Ignored {ignoredDirectives} include/raw directive(s) for security."));
            losses.Add(new LossItem("Directives", "External include and raw directives are ignored.", ignoredDirectives));
        }

        var metadata = new DocumentMetadata(title, sourceFormat: RstDescriptor.Id);
        return new FormatReadResult(new Document(blocks, metadata), diagnostics, losses);
    }

    private static void ProcessRstLine(
        string[] lines,
        ref int index,
        ConversionOptions options,
        List<BlockNode> blocks,
        List<char> underlineStack,
        List<string> paragraphBuffer,
        ref int ignoredDirectives,
        ref string? title)
    {
        var trimmed = lines[index].Trim();
        if (IsSectionHeadingLine(lines, index, trimmed))
        {
            FlushParagraph(paragraphBuffer, blocks);
            var level = ResolveHeadingLevel(underlineStack, lines[index + 1].Trim()[0]);
            title ??= trimmed;
            blocks.Add(new HeadingNode(level, ParseInlines(trimmed)));
            index++;
            return;
        }

        if (IsIgnoredExternalDirective(trimmed))
        {
            FlushParagraph(paragraphBuffer, blocks);
            ignoredDirectives++;
            SkipDirectiveBody(lines, ref index);
            return;
        }

        if (trimmed.StartsWith(".. code-block::", StringComparison.OrdinalIgnoreCase))
        {
            FlushParagraph(paragraphBuffer, blocks);
            var lang = trimmed[".. code-block::".Length..].Trim();
            var codeLines = CollectIndentedBlock(lines, ref index);
            blocks.Add(new CodeBlockNode(string.Join('\n', codeLines), string.IsNullOrWhiteSpace(lang) ? null : lang));
            return;
        }

        if (trimmed is "::")
        {
            FlushParagraph(paragraphBuffer, blocks);
            var codeLines = CollectIndentedBlock(lines, ref index);
            blocks.Add(new CodeBlockNode(string.Join('\n', codeLines)));
            return;
        }

        if (trimmed.StartsWith(".. ", StringComparison.Ordinal))
        {
            FlushParagraph(paragraphBuffer, blocks);
            AddDirectiveIfRequested(trimmed, options, blocks);
            return;
        }

        if (IsUnorderedItem(trimmed) || IsOrderedItem(trimmed))
        {
            FlushParagraph(paragraphBuffer, blocks);
            ReadRstList(lines, ref index, IsOrderedItem(trimmed), blocks);
            return;
        }

        if (trimmed.Length == 0)
        {
            FlushParagraph(paragraphBuffer, blocks);
            return;
        }

        if (trimmed.EndsWith("::", StringComparison.Ordinal))
        {
            ReadLiteralParagraphAndCode(lines, ref index, trimmed, paragraphBuffer, blocks);
            return;
        }

        paragraphBuffer.Add(trimmed);
    }

    private static bool IsSectionHeadingLine(string[] lines, int index, string trimmed) =>
        index + 1 < lines.Length &&
        !string.IsNullOrWhiteSpace(trimmed) &&
        IsSectionUnderline(lines[index + 1].Trim(), trimmed.Length);

    private static bool IsIgnoredExternalDirective(string trimmed) =>
        trimmed.StartsWith(".. include::", StringComparison.OrdinalIgnoreCase) ||
        trimmed.StartsWith(".. raw::", StringComparison.OrdinalIgnoreCase);

    private static void SkipDirectiveBody(string[] lines, ref int index)
    {
        while (index + 1 < lines.Length && (lines[index + 1].StartsWith("   ", StringComparison.Ordinal) || lines[index + 1].Length == 0))
        {
            index++;
        }
    }

    private static void AddDirectiveIfRequested(string trimmed, ConversionOptions options, List<BlockNode> blocks)
    {
        if (options.IncludeComments)
        {
            blocks.Add(new UnknownNode("rst", "directive", trimmed));
        }
    }

    private static void ReadRstList(string[] lines, ref int index, bool ordered, List<BlockNode> blocks)
    {
        var items = new List<ListItemNode>();
        while (index < lines.Length && MatchesRstListType(lines[index].Trim(), ordered))
        {
            items.Add(new ListItemNode([new ParagraphNode(ParseInlines(StripListMarker(lines[index].Trim())))]));
            index++;
        }

        index--;
        blocks.Add(new ListNode(ordered, items));
    }

    private static bool MatchesRstListType(string line, bool ordered) =>
        ordered ? IsOrderedItem(line) : IsUnorderedItem(line);

    private static void ReadLiteralParagraphAndCode(
        string[] lines,
        ref int index,
        string trimmed,
        List<string> paragraphBuffer,
        List<BlockNode> blocks)
    {
        paragraphBuffer.Add(trimmed[..^1]);
        FlushParagraph(paragraphBuffer, blocks);
        var codeLines = CollectIndentedBlock(lines, ref index);
        if (codeLines.Count > 0)
        {
            blocks.Add(new CodeBlockNode(string.Join('\n', codeLines)));
        }
    }

    private static bool IsSectionUnderline(string candidate, int titleLength)
    {
        if (candidate.Length < Math.Max(3, titleLength))
        {
            return false;
        }

        var first = candidate[0];
        if (!SectionCharacters.Contains(first, StringComparison.Ordinal))
        {
            return false;
        }

        var i = 1;
        while (i < candidate.Length && candidate[i] == first)
        {
            i++;
        }

        return i == candidate.Length;
    }

    private static int ResolveHeadingLevel(List<char> stack, char marker)
    {
        var idx = stack.IndexOf(marker);
        if (idx < 0)
        {
            stack.Add(marker);
            idx = stack.Count - 1;
        }

        return Math.Clamp(idx + 1, 1, 6);
    }

    private static List<string> CollectIndentedBlock(string[] lines, ref int index)
    {
        var collected = new List<string>();
        while (index + 1 < lines.Length && TryConsumeIndentedLine(lines[index + 1], collected))
        {
            index++;
        }

        return collected;
    }

    private static bool TryConsumeIndentedLine(string next, List<string> collected)
    {
        if (next.Length == 0)
        {
            AppendEmptyLineIfNotLeading(collected);
            return true;
        }

        if (next.StartsWith("   ", StringComparison.Ordinal) || next.StartsWith('\t', StringComparison.Ordinal))
        {
            var dedented = next.StartsWith('\t', StringComparison.Ordinal) ? next[1..] : next[3..];
            collected.Add(dedented.TrimStart());
            return true;
        }

        return false;
    }

    private static void AppendEmptyLineIfNotLeading(List<string> collected)
    {
        if (collected.Count > 0)
        {
            collected.Add(string.Empty);
        }
    }

    private static bool IsUnorderedItem(string line) =>
        line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal);

    private static bool IsOrderedItem(string line) => OrderedPrefixRegex().IsMatch(line);

    private static string StripListMarker(string line)
    {
        if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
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
            var label = match.Groups["llabel"].Value.Trim();
            var target = match.Groups["ltarget"].Value.Trim();
            inlines.Add(new LinkNode(target, [new TextRunNode(label)]));
            return;
        }

        if (match.Groups["code"].Success)
        {
            inlines.Add(new CodeSpanNode(match.Groups["code"].Value));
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
        }
    }

    [GeneratedRegex(@"^(?:\d+|#)\.\s+")]
    private static partial Regex OrderedPrefixRegex();

    [GeneratedRegex(
        @"(?<link>`(?<llabel>[^`<]+)<(?<ltarget>[^>]+)>`_)|``(?<code>[^`]+)``|\*\*(?<strong>[^*\r\n]+)\*\*|\*(?<em>[^*\r\n]+)\*")]
    private static partial Regex InlineTokenRegex();
}
