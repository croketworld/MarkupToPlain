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

namespace MarkupToPlain.Formats.Subtitles;

/// <summary>Reads SubRip (SRT) subtitle cues while preserving timecodes and cue text.</summary>
public sealed partial class SrtFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for SubRip SRT.</summary>
    public static FormatDescriptor SrtDescriptor { get; } = new(
        new FormatIdentifier("srt"),
        "SubRip Subtitle (SRT)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".srt"],
        ["application/x-subrip"],
        "SubRip SRT",
        "Extracts numbered subtitle cues, start/end timestamps, and cue text.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => SrtDescriptor;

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
        var blocks = ParseCues(text);
        var metadata = new DocumentMetadata(sourceFormat: SrtDescriptor.Id);
        return new FormatReadResult(new Document(blocks, metadata));
    }

    private static List<BlockNode> ParseCues(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var blocks = new List<BlockNode>();
        var i = 0;

        while (i < lines.Length)
        {
            i = ParseNextCue(lines, i, blocks);
        }

        return blocks;
    }

    private static int ParseNextCue(string[] lines, int index, List<BlockNode> blocks)
    {
        var i = SkipBlankLines(lines, index);
        if (i >= lines.Length)
        {
            return i;
        }

        var cueNumber = ReadOptionalCueNumber(lines, ref i);
        if (i >= lines.Length)
        {
            return i;
        }

        var timecode = ReadOptionalTimecode(lines, ref i);
        var textLines = ReadCueTextLines(lines, ref i);
        AddCueParagraphIfAny(textLines, cueNumber, timecode, blocks);
        return i;
    }

    private static int SkipBlankLines(string[] lines, int index)
    {
        while (index < lines.Length && string.IsNullOrWhiteSpace(lines[index]))
        {
            index++;
        }

        return index;
    }

    private static string? ReadOptionalCueNumber(string[] lines, ref int index)
    {
        var cueIndexLine = lines[index].Trim();
        if (!int.TryParse(cueIndexLine, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            return null;
        }

        index++;
        return cueIndexLine;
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
        var textLines = new List<string>();
        while (index < lines.Length && !string.IsNullOrWhiteSpace(lines[index]))
        {
            textLines.Add(HtmlTagRegex().Replace(lines[index].Trim(), string.Empty));
            index++;
        }

        return textLines;
    }

    private static void AddCueParagraphIfAny(
        List<string> textLines,
        string? cueNumber,
        string? timecode,
        List<BlockNode> blocks)
    {
        if (textLines.Count == 0)
        {
            return;
        }

        var attrs = new List<DocumentProperty>();
        AddAttributeIfNotNull(attrs, "cue", cueNumber);
        AddAttributeIfNotNull(attrs, "timecode", timecode);

        var time = timecode is null ? string.Empty : $"[{TimePattern().Match(timecode).Value.TrimEnd()}] ";
        var inlines = new List<InlineNode>();
        foreach (var line in textLines)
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

    [GeneratedRegex(@"</?[A-Za-z][^>]*>|\{\\[^}]*\}")]
    private static partial Regex HtmlTagRegex();

    /// <summary>The two times, without the position on the screen that may follow.</summary>
    [GeneratedRegex(@"^.*?-->\s*\S*")]
    private static partial Regex TimePattern();
}
