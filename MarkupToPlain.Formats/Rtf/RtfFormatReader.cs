using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Rtf;

/// <summary>Reads Rich Text Format (RTF) using a stateful group and destination parser rather than regex stripping.</summary>
public sealed class RtfFormatReader : IFormatReader
{
    private static readonly HashSet<string> IgnoredDestinations = new(StringComparer.OrdinalIgnoreCase)
    {
        "fonttbl", "colortbl", "stylesheet", "info", "pict", "object", "header", "footer",
        "headerl", "headerr", "headerf", "footerl", "footerr", "footerf", "footnote",
        "listtable", "listoverridetable", "revtbl", "rsidtbl", "generator"
    };

    /// <summary>Gets the canonical descriptor for RTF.</summary>
    public static FormatDescriptor RtfDescriptor { get; } = new(
        new FormatIdentifier("rtf"),
        "Rich Text Format (RTF)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".rtf"],
        ["application/rtf", "text/rtf"],
        "RTF 1.9 subset",
        "Stateful group/destination parser handling Unicode \\uN, hex \\'hh, and paragraph controls.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => RtfDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var rtf = await FormatInputTextReader.ReadTextAsync(input, options, cancellationToken).ConfigureAwait(false);
        var diagnostics = new List<Diagnostic>();
        var trimmed = rtf.TrimStart();
        if (!trimmed.StartsWith("{\\rtf", StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, "Input does not start with an RTF header ({\\rtf)."));
            return new FormatReadResult(null, diagnostics);
        }

        var paragraphs = ParseRtfParagraphs(trimmed, options.MaxDepth, diagnostics);
        if (diagnostics.Count > 0)
        {
            return new FormatReadResult(null, diagnostics);
        }

        var blocks = new List<BlockNode>(paragraphs.Count);
        for (var i = 0; i < paragraphs.Count; i++)
        {
            AddParagraphIfNotBlank(paragraphs[i], blocks);
        }

        return new FormatReadResult(new Document(blocks, new DocumentMetadata(sourceFormat: RtfDescriptor.Id)));
    }

    private static void AddParagraphIfNotBlank(string paragraph, List<BlockNode> blocks)
    {
        if (!string.IsNullOrWhiteSpace(paragraph))
        {
            blocks.Add(new ParagraphNode([new TextRunNode(paragraph.Trim())]));
        }
    }

    private static List<string> ParseRtfParagraphs(string rtf, int maxDepth, List<Diagnostic> diagnostics)
    {
        var stack = new Stack<RtfGroupState>();
        stack.Push(new RtfGroupState(1, false));

        var paragraphs = new List<string>();
        var current = new StringBuilder();
        var skipFallbackChars = 0;

        var i = 0;
        var aborted = false;
        while (i < rtf.Length && !aborted)
        {
            aborted = !AdvanceRtfIndex(rtf, ref i, maxDepth, stack, paragraphs, current, ref skipFallbackChars, diagnostics);
        }

        if (!aborted && current.Length > 0)
        {
            paragraphs.Add(current.ToString());
        }

        return paragraphs;
    }

    private static bool AdvanceRtfIndex(
        string rtf,
        ref int index,
        int maxDepth,
        Stack<RtfGroupState> stack,
        List<string> paragraphs,
        StringBuilder current,
        ref int skipFallbackChars,
        List<Diagnostic> diagnostics)
    {
        if (!ProcessRtfChar(rtf, ref index, maxDepth, stack, paragraphs, current, ref skipFallbackChars, diagnostics))
        {
            return false;
        }

        index++;
        return true;
    }

    private static bool ProcessRtfChar(
        string rtf,
        ref int index,
        int maxDepth,
        Stack<RtfGroupState> stack,
        List<string> paragraphs,
        StringBuilder current,
        ref int skipFallbackChars,
        List<Diagnostic> diagnostics)
    {
        var ch = rtf[index];
        var state = stack.Peek();

        if (ch is '\r' or '\n')
        {
            return true;
        }

        if (ch == '{')
        {
            return TryOpenGroup(state, maxDepth, stack, ref skipFallbackChars, diagnostics);
        }

        if (ch == '}')
        {
            CloseGroup(stack, ref skipFallbackChars);
            return true;
        }

        if (ch != '\\')
        {
            AppendPlainChar(ch, state, current, ref skipFallbackChars);
            return true;
        }

        if (index + 1 >= rtf.Length)
        {
            return true;
        }

        ProcessEscapeSequence(rtf, ref index, state, stack, paragraphs, current, ref skipFallbackChars);
        return true;
    }

    private static bool TryOpenGroup(
        RtfGroupState state,
        int maxDepth,
        Stack<RtfGroupState> stack,
        ref int skipFallbackChars,
        List<Diagnostic> diagnostics)
    {
        if (stack.Count >= maxDepth)
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.DepthLimitExceeded, DiagnosticSeverity.Error, $"RTF group nesting exceeded MaxDepth ({maxDepth})."));
            return false;
        }

        stack.Push(state);
        skipFallbackChars = 0;
        return true;
    }

    private static void CloseGroup(Stack<RtfGroupState> stack, ref int skipFallbackChars)
    {
        if (stack.Count > 1)
        {
            stack.Pop();
        }

        skipFallbackChars = 0;
    }

    private static void AppendPlainChar(char ch, RtfGroupState state, StringBuilder current, ref int skipFallbackChars)
    {
        if (skipFallbackChars > 0)
        {
            skipFallbackChars--;
            return;
        }

        if (!state.IsIgnoredDestination)
        {
            current.Append(ch);
        }
    }

    private static void ProcessEscapeSequence(
        string rtf,
        ref int index,
        RtfGroupState state,
        Stack<RtfGroupState> stack,
        List<string> paragraphs,
        StringBuilder current,
        ref int skipFallbackChars)
    {
        var next = rtf[++index];
        if (next == '*')
        {
            ReplaceTopState(stack, state with { IsIgnoredDestination = true });
            return;
        }

        if (next is '\\' or '{' or '}')
        {
            AppendPlainChar(next, state, current, ref skipFallbackChars);
            return;
        }

        if (next == '\'' && index + 2 < rtf.Length)
        {
            ProcessHexEscape(rtf, ref index, state, current, ref skipFallbackChars);
            return;
        }

        if (next == '~')
        {
            AppendSpaceIfNotIgnored(state, current);
            return;
        }

        if (char.IsLetter(next))
        {
            ProcessControlWord(rtf, ref index, state, stack, paragraphs, current, ref skipFallbackChars);
        }
    }

    private static void AppendSpaceIfNotIgnored(RtfGroupState state, StringBuilder current)
    {
        if (!state.IsIgnoredDestination)
        {
            current.Append(' ');
        }
    }

    private static void ProcessHexEscape(
        string rtf,
        ref int index,
        RtfGroupState state,
        StringBuilder current,
        ref int skipFallbackChars)
    {
        var hex = rtf.Substring(index + 1, 2);
        index += 2;
        if (skipFallbackChars > 0)
        {
            skipFallbackChars--;
            return;
        }

        if (!state.IsIgnoredDestination && byte.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            current.Append((char)b);
        }
    }

    private static void ProcessControlWord(
        string rtf,
        ref int index,
        RtfGroupState state,
        Stack<RtfGroupState> stack,
        List<string> paragraphs,
        StringBuilder current,
        ref int skipFallbackChars)
    {
        var controlWord = ReadControlWord(rtf, ref index);
        var paramText = ReadControlParameter(rtf, ref index);
        ConsumeOptionalSpaceDelimiter(rtf, ref index);

        if (IgnoredDestinations.Contains(controlWord))
        {
            ReplaceTopState(stack, state with { IsIgnoredDestination = true });
            return;
        }

        if (string.Equals(controlWord, "uc", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(paramText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var uc) &&
            uc >= 0)
        {
            ReplaceTopState(stack, state with { UnicodeSkipCount = uc });
            return;
        }

        if (state.IsIgnoredDestination)
        {
            return;
        }

        if (string.Equals(controlWord, "u", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(paramText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var unicodeValue))
        {
            var codePoint = unicodeValue < 0 ? unicodeValue + 65536 : unicodeValue;
            current.Append((char)codePoint);
            skipFallbackChars = state.UnicodeSkipCount;
            return;
        }

        ApplyControlWordAction(controlWord, paragraphs, current);
    }

    private static string ReadControlWord(string rtf, ref int index)
    {
        var wordStart = index;
        while (index + 1 < rtf.Length && char.IsLetter(rtf[index + 1]))
        {
            index++;
        }

        return rtf.Substring(wordStart, index - wordStart + 1);
    }

    private static string ReadControlParameter(string rtf, ref int index)
    {
        var paramBuilder = new StringBuilder();
        if (index + 1 >= rtf.Length || (rtf[index + 1] != '-' && !char.IsDigit(rtf[index + 1])))
        {
            return string.Empty;
        }

        paramBuilder.Append(rtf[++index]);
        while (index + 1 < rtf.Length && char.IsDigit(rtf[index + 1]))
        {
            paramBuilder.Append(rtf[++index]);
        }

        return paramBuilder.ToString();
    }

    private static void ConsumeOptionalSpaceDelimiter(string rtf, ref int index)
    {
        if (index + 1 < rtf.Length && rtf[index + 1] == ' ')
        {
            index++;
        }
    }

    private static void ReplaceTopState(Stack<RtfGroupState> stack, RtfGroupState updated)
    {
        stack.Pop();
        stack.Push(updated);
    }

    private static void ApplyControlWordAction(string controlWord, List<string> paragraphs, StringBuilder current)
    {
        if (controlWord is "par" or "line" or "row")
        {
            paragraphs.Add(current.ToString());
            current.Clear();
            return;
        }

        if (controlWord is "tab" or "cell")
        {
            current.Append(' ');
        }
    }
}
