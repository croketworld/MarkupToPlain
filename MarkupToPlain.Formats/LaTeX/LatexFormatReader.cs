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

namespace MarkupToPlain.Formats.LaTeX;

/// <summary>Reads a declared semantic subset of LaTeX documents without executing TeX macros or file inputs.</summary>
public sealed partial class LatexFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for LaTeX.</summary>
    public static FormatDescriptor LatexDescriptor { get; } = new(
        new FormatIdentifier("latex"),
        "LaTeX",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".tex", ".latex"],
        ["application/x-tex", "text/x-tex"],
        "LaTeX2e subset",
        "Extracts title, author, sectioning commands, itemize/enumerate lists, verbatim code, math spans, and basic inline styling. External \\input/\\include are ignored.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => LatexDescriptor;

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

        string? title = null;
        string? author = null;
        var paragraphBuffer = new List<string>();
        var ignoredExternalCount = 0;
        var unknownMacroCount = 0;

        for (var i = 0; i < lines.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProcessLatexLine(
                lines,
                ref i,
                blocks,
                paragraphBuffer,
                ref title,
                ref author,
                ref ignoredExternalCount,
                ref unknownMacroCount);
        }

        FlushParagraph(paragraphBuffer, blocks);

        if (ignoredExternalCount > 0)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.ActiveContentIgnored,
                DiagnosticSeverity.Info,
                $"Ignored {ignoredExternalCount} \\input/\\include directive(s) for security."));
            losses.Add(new LossItem("ExternalInputs", "LaTeX external file inclusion is disabled.", ignoredExternalCount));
        }

        if (unknownMacroCount > 0)
        {
            losses.Add(new LossItem("UnknownCommands", "Unrecognized LaTeX commands were preserved as opaque blocks.", unknownMacroCount));
        }

        var metadata = new DocumentMetadata(title, author, sourceFormat: LatexDescriptor.Id);
        return new FormatReadResult(new Document(blocks, metadata), diagnostics, losses);
    }

    private static void ProcessLatexLine(
        string[] lines,
        ref int index,
        List<BlockNode> blocks,
        List<string> paragraphBuffer,
        ref string? title,
        ref string? author,
        ref int ignoredExternalCount,
        ref int unknownMacroCount)
    {
        var trimmed = StripLineComment(lines[index]).Trim();
        if (IsExternalInputLine(trimmed))
        {
            FlushParagraph(paragraphBuffer, blocks);
            ignoredExternalCount++;
            return;
        }

        if (ExtractCommandArg(trimmed, "title") is string foundTitle)
        {
            title ??= foundTitle;
            return;
        }

        if (ExtractCommandArg(trimmed, "author") is string foundAuthor)
        {
            author ??= foundAuthor;
            return;
        }

        if (TryMatchSection(trimmed, out var level, out var headingTitle))
        {
            FlushParagraph(paragraphBuffer, blocks);
            blocks.Add(new HeadingNode(level, ParseInlines(headingTitle)));
            return;
        }

        if (trimmed.StartsWith("\\begin{verbatim}", StringComparison.Ordinal))
        {
            FlushParagraph(paragraphBuffer, blocks);
            ReadVerbatimBlock(lines, ref index, blocks);
            return;
        }

        if (trimmed.StartsWith("\\begin{itemize}", StringComparison.Ordinal) ||
            trimmed.StartsWith("\\begin{enumerate}", StringComparison.Ordinal))
        {
            FlushParagraph(paragraphBuffer, blocks);
            ReadLatexList(lines, ref index, trimmed, blocks);
            return;
        }

        if (IsPreambleControl(trimmed))
        {
            FlushParagraph(paragraphBuffer, blocks);
            return;
        }

        if (IsUnknownCommandLine(trimmed))
        {
            FlushParagraph(paragraphBuffer, blocks);
            unknownMacroCount++;
            blocks.Add(new UnknownNode("latex", "command", trimmed));
            return;
        }

        if (trimmed.Length == 0)
        {
            FlushParagraph(paragraphBuffer, blocks);
            return;
        }

        paragraphBuffer.Add(trimmed);
    }

    private static bool IsExternalInputLine(string trimmed) =>
        trimmed.StartsWith("\\input{", StringComparison.Ordinal) ||
        trimmed.StartsWith("\\include{", StringComparison.Ordinal);

    private static bool IsPreambleControl(string trimmed) =>
        trimmed.StartsWith("\\documentclass", StringComparison.Ordinal) ||
        trimmed.StartsWith("\\usepackage", StringComparison.Ordinal) ||
        trimmed.StartsWith("\\begin{document}", StringComparison.Ordinal) ||
        trimmed.StartsWith("\\end{document}", StringComparison.Ordinal) ||
        trimmed.StartsWith("\\maketitle", StringComparison.Ordinal);

    private static bool IsUnknownCommandLine(string trimmed) =>
        trimmed.StartsWith('\\', StringComparison.Ordinal) &&
        !trimmed.StartsWith("\\textbf{", StringComparison.Ordinal) &&
        !trimmed.StartsWith("\\emph{", StringComparison.Ordinal) &&
        !trimmed.StartsWith("\\textit{", StringComparison.Ordinal) &&
        !trimmed.StartsWith("\\texttt{", StringComparison.Ordinal) &&
        !trimmed.StartsWith("\\href{", StringComparison.Ordinal);

    private static void ReadVerbatimBlock(string[] lines, ref int index, List<BlockNode> blocks)
    {
        var codeLines = new List<string>();
        index++;

        while (index < lines.Length && !lines[index].Trim().StartsWith("\\end{verbatim}", StringComparison.Ordinal))
        {
            codeLines.Add(lines[index]);
            index++;
        }

        blocks.Add(new CodeBlockNode(string.Join('\n', codeLines)));
    }

    private static void ReadLatexList(string[] lines, ref int index, string headerLine, List<BlockNode> blocks)
    {
        var ordered = headerLine.StartsWith("\\begin{enumerate}", StringComparison.Ordinal);
        var endMarker = ordered ? "\\end{enumerate}" : "\\end{itemize}";
        var items = new List<ListItemNode>();
        index++;

        while (index < lines.Length && !lines[index].Trim().StartsWith(endMarker, StringComparison.Ordinal))
        {
            AddLatexListItemIfPresent(lines[index], items);
            index++;
        }

        blocks.Add(new ListNode(ordered, items));
    }

    private static void AddLatexListItemIfPresent(string rawLine, List<ListItemNode> items)
    {
        var itemTrimmed = StripLineComment(rawLine).Trim();
        if (!itemTrimmed.StartsWith("\\item", StringComparison.Ordinal))
        {
            return;
        }

        var body = itemTrimmed["\\item".Length..].Trim();
        items.Add(new ListItemNode([new ParagraphNode(ParseInlines(body))]));
    }

    private static string StripLineComment(string line)
    {
        var i = 0;
        while (i < line.Length && !IsCommentStart(line, i))
        {
            i++;
        }

        return i < line.Length ? line[..i] : line;
    }

    private static bool IsCommentStart(string line, int index) =>
        line[index] == '%' && (index == 0 || line[index - 1] != '\\');

    private static string? ExtractCommandArg(string line, string commandName)
    {
        var prefix = string.Concat("\\", commandName, "{");
        if (!line.StartsWith(prefix, StringComparison.Ordinal) || !line.EndsWith('}', StringComparison.Ordinal))
        {
            return null;
        }

        return line[prefix.Length..^1].Trim();
    }

    private static bool TryMatchSection(string line, out int level, out string title)
    {
        var match = SectionRegex().Match(line);
        if (!match.Success)
        {
            level = 0;
            title = string.Empty;
            return false;
        }

        level = match.Groups[1].Value switch
        {
            "part" or "chapter" or "section" => 1,
            "subsection" => 2,
            "subsubsection" => 3,
            _ => 4
        };
        title = match.Groups[2].Value.Trim();
        return true;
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
        var match = LatexInlineRegex().Match(text, pos);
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
        if (match.Groups["href"].Success)
        {
            inlines.Add(new LinkNode(match.Groups["target"].Value, [new TextRunNode(match.Groups["label"].Value)]));
            return;
        }

        if (match.Groups["bf"].Success)
        {
            inlines.Add(new StrongNode([new TextRunNode(match.Groups["bf"].Value)]));
            return;
        }

        if (match.Groups["em"].Success)
        {
            inlines.Add(new EmphasisNode([new TextRunNode(match.Groups["em"].Value)]));
            return;
        }

        if (match.Groups["tt"].Success)
        {
            inlines.Add(new CodeSpanNode(match.Groups["tt"].Value));
            return;
        }

        if (match.Groups["math"].Success)
        {
            inlines.Add(new InlineMathNode(match.Groups["math"].Value, "tex"));
        }
    }

    [GeneratedRegex(@"^\\(part|chapter|section|subsection|subsubsection|paragraph)\*?\{([^}]*)\}$")]
    private static partial Regex SectionRegex();

    [GeneratedRegex(
        @"(?<href>\\href\{(?<target>[^}]*)\}\{(?<label>[^}]*)\})|\\textbf\{(?<bf>[^}]*)\}|\\(?:emph|textit)\{(?<em>[^}]*)\}|\\texttt\{(?<tt>[^}]*)\}|\$(?<math>[^$\r\n]+)\$")]
    private static partial Regex LatexInlineRegex();
}
