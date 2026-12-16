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

namespace MarkupToPlain.Formats.Typst;

/// <summary>Reads a declared semantic subset of Typst documents without evaluating scripting or imports.</summary>
public sealed partial class TypstFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for Typst.</summary>
    public static FormatDescriptor TypstDescriptor { get; } = new(
        new FormatIdentifier("typst"),
        "Typst",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".typ"],
        ["text/x-typst"],
        "Typst subset",
        "Supports = headings, bulleted/numbered lists, fenced code, *strong*, _emphasis_, #link(...), and $math$. Scripting directives (#import/#include) are ignored.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => TypstDescriptor;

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

        var paragraphBuffer = new List<string>();
        var ignoredDirectives = 0;

        for (var i = 0; i < lines.Length; i++)
        {
            i = ProcessTypstLine(lines, i, paragraphBuffer, blocks, ref ignoredDirectives);
        }

        FlushParagraph(paragraphBuffer, blocks);

        if (ignoredDirectives > 0)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.ActiveContentIgnored,
                DiagnosticSeverity.Info,
                $"Ignored {ignoredDirectives} Typst scripting/import directive(s)."));
            losses.Add(new LossItem("TypstDirectives", "Typst scripting directives are not evaluated.", ignoredDirectives));
        }

        return new FormatReadResult(new Document(blocks, new DocumentMetadata(sourceFormat: TypstDescriptor.Id)), diagnostics, losses);
    }

    private static int ProcessTypstLine(
        string[] lines,
        int index,
        List<string> paragraphBuffer,
        List<BlockNode> blocks,
        ref int ignoredDirectives)
    {
        var trimmed = lines[index].Trim();
        if (IsDirectiveLine(trimmed))
        {
            FlushParagraph(paragraphBuffer, blocks);
            ignoredDirectives++;
            return index;
        }

        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            FlushParagraph(paragraphBuffer, blocks);
            return ReadCodeBlock(lines, index, trimmed[3..].Trim(), blocks);
        }

        var headingLevel = CountLeadingEquals(trimmed);
        if (headingLevel is >= 1 and <= 6 && trimmed.Length > headingLevel && trimmed[headingLevel] == ' ')
        {
            FlushParagraph(paragraphBuffer, blocks);
            blocks.Add(new HeadingNode(headingLevel, ParseInlines(trimmed[(headingLevel + 1)..].Trim())));
            return index;
        }

        if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("+ ", StringComparison.Ordinal))
        {
            FlushParagraph(paragraphBuffer, blocks);
            return ReadTypstList(lines, index, trimmed.StartsWith("+ ", StringComparison.Ordinal), blocks);
        }

        if (trimmed.Length == 0)
        {
            FlushParagraph(paragraphBuffer, blocks);
            return index;
        }

        paragraphBuffer.Add(trimmed);
        return index;
    }

    private static bool IsDirectiveLine(string trimmed) =>
        trimmed.StartsWith("#import", StringComparison.Ordinal) ||
        trimmed.StartsWith("#include", StringComparison.Ordinal) ||
        trimmed.StartsWith("#set", StringComparison.Ordinal) ||
        trimmed.StartsWith("#let", StringComparison.Ordinal);

    private static int ReadCodeBlock(string[] lines, int startIndex, string lang, List<BlockNode> blocks)
    {
        var codeLines = new List<string>();
        var i = startIndex + 1;
        while (i < lines.Length && !lines[i].Trim().StartsWith("```", StringComparison.Ordinal))
        {
            codeLines.Add(lines[i]);
            i++;
        }

        blocks.Add(new CodeBlockNode(string.Join('\n', codeLines), string.IsNullOrWhiteSpace(lang) ? null : lang));
        return i;
    }

    private static int ReadTypstList(string[] lines, int startIndex, bool ordered, List<BlockNode> blocks)
    {
        var prefix = ordered ? "+ " : "- ";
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

    private static int CountLeadingEquals(string line)
    {
        var count = 0;
        while (count < line.Length && line[count] == '=')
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
        var match = TypstInlineRegex().Match(text, pos);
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
            var target = match.Groups["target"].Value;
            var label = match.Groups["label"].Success ? match.Groups["label"].Value : target;
            inlines.Add(new LinkNode(target, [new TextRunNode(label)]));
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
            return;
        }

        if (match.Groups["math"].Success)
        {
            inlines.Add(new InlineMathNode(match.Groups["math"].Value.Trim(), "typst"));
        }
    }

    [GeneratedRegex(
        @"(?<link>#link\(""(?<target>[^""]+)""\)(?:\[(?<label>[^\]]*)\])?)|\*(?<strong>[^*\r\n]+)\*|_(?<em>[^_\r\n]+)_|`(?<code>[^`\r\n]+)`|\$(?<math>[^$\r\n]+)\$")]
    private static partial Regex TypstInlineRegex();
}
