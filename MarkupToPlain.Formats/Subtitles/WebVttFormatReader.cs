using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Subtitles;

/// <summary>Reads WebVTT subtitle tracks while preserving cue timestamps and ignoring STYLE/NOTE blocks.</summary>
public sealed partial class WebVttFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for WebVTT.</summary>
    public static FormatDescriptor WebVttDescriptor { get; } = new(
        new FormatIdentifier("webvtt"),
        "WebVTT",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".vtt"],
        ["text/vtt"],
        "W3C WebVTT",
        "Extracts WebVTT cues and timestamps while stripping inline voice/formatting tags.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => WebVttDescriptor;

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
        var diagnostics = new List<Diagnostic>();
        var blocks = new List<BlockNode>();
        var lines = text.ReplaceLineEndings("\n").Split('\n');

        var i = ValidateVttHeader(lines, diagnostics);
        while (i < lines.Length)
        {
            i = ParseNextVttEntry(lines, i, blocks);
        }

        return new FormatReadResult(new Document(blocks, new DocumentMetadata(sourceFormat: WebVttDescriptor.Id)), diagnostics);
    }

    private static int ValidateVttHeader(string[] lines, List<Diagnostic> diagnostics)
    {
        if (lines.Length > 0 && lines[0].TrimStart('\uFEFF').StartsWith("WEBVTT", StringComparison.Ordinal))
        {
            return 1;
        }

        diagnostics.Add(new Diagnostic(
            DiagnosticCodes.InvalidSyntax,
            DiagnosticSeverity.Warning,
            "WebVTT file is missing the required 'WEBVTT' header signature."));
        return 0;
    }

    private static int ParseNextVttEntry(string[] lines, int index, List<BlockNode> blocks)
    {
        var i = SkipBlankLines(lines, index);
        if (i >= lines.Length)
        {
            return i;
        }

        var headerLine = lines[i].Trim();
        if (IsMetadataBlockHeader(headerLine))
        {
            return SkipUntilBlankLine(lines, i);
        }

        var cueId = ReadOptionalCueId(headerLine, ref i);
        if (i >= lines.Length)
        {
            return i;
        }

        var timecode = ReadOptionalTimecode(lines, ref i);
        var cueLines = ReadCueTextLines(lines, ref i);
        AddCueParagraphIfAny(cueLines, cueId, timecode, blocks);
        return i;
    }

    private static bool IsMetadataBlockHeader(string headerLine) =>
        headerLine.StartsWith("NOTE", StringComparison.Ordinal) ||
        headerLine.StartsWith("STYLE", StringComparison.Ordinal) ||
        headerLine.StartsWith("REGION", StringComparison.Ordinal);

    private static int SkipBlankLines(string[] lines, int index)
    {
        while (index < lines.Length && string.IsNullOrWhiteSpace(lines[index]))
        {
            index++;
        }

        return index;
    }

    private static int SkipUntilBlankLine(string[] lines, int index)
    {
        while (index < lines.Length && !string.IsNullOrWhiteSpace(lines[index]))
        {
            index++;
        }

        return index;
    }

    private static string? ReadOptionalCueId(string headerLine, ref int index)
    {
        if (headerLine.Contains("-->", StringComparison.Ordinal))
        {
            return null;
        }

        index++;
        return headerLine;
    }

    private static string? ReadOptionalTimecode(string[] lines, ref int index)
    {
        if (!lines[index].Contains("-->", StringComparison.Ordinal))
        {
            return null;
        }

        var timecode = lines[index].Trim();
        index++;
        return timecode;
    }

    private static List<string> ReadCueTextLines(string[] lines, ref int index)
    {
        var cueLines = new List<string>();
        while (index < lines.Length && !string.IsNullOrWhiteSpace(lines[index]))
        {
            cueLines.Add(WebUtility.HtmlDecode(TagStripRegex().Replace(VoicePattern().Replace(lines[index].Trim(), "${name}: "), string.Empty)));
            index++;
        }

        return cueLines;
    }

    private static void AddCueParagraphIfAny(
        List<string> cueLines,
        string? cueId,
        string? timecode,
        List<BlockNode> blocks)
    {
        if (cueLines.Count == 0)
        {
            return;
        }

        var attrs = new List<DocumentProperty>();
        AddAttributeIfNotNull(attrs, "cue", cueId);
        AddAttributeIfNotNull(attrs, "timecode", timecode);

        var time = timecode is null ? string.Empty : $"[{TimePattern().Match(timecode).Value.TrimEnd()}] ";
        var inlines = new List<InlineNode>();
        foreach (var line in cueLines)
        {
            if (inlines.Count > 0)
            {
                inlines.Add(new LineBreakNode(isHard: true));
            }

            inlines.Add(new TextRunNode(inlines.Count == 0 ? time + line : line));
        }

        blocks.Add(new ParagraphNode(inlines, attributes: attrs));
    }

    private static void AddAttributeIfNotNull(List<DocumentProperty> attrs, string name, string? value)
    {
        if (value is not null)
        {
            attrs.Add(new DocumentProperty(name, value));
        }
    }

    [GeneratedRegex(@"<v(?:\.[^\s>]*)?\s+(?<name>[^>]+)>")]
    private static partial Regex VoicePattern();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagStripRegex();

    /// <summary>The two times, without the position on the screen that may follow.</summary>
    [GeneratedRegex(@"^.*?-->\s*\S*")]
    private static partial Regex TimePattern();
}
