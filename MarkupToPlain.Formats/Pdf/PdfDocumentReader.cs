using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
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

namespace MarkupToPlain.Formats.Pdf;

/// <summary>Extracts selectable text from PDF content streams and distinguishes scanned/image-only PDFs without executing PDF JavaScript.</summary>
public sealed partial class PdfDocumentReader : IFormatReader
{
    private const int MaxDecompressedStreamBytes = 4 * 1024 * 1024;

    /// <summary>Gets the canonical descriptor for PDF.</summary>
    public static FormatDescriptor PdfDescriptor { get; } = new(
        new FormatIdentifier("pdf"),
        "PDF (Textual Adapter)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".pdf"],
        ["application/pdf"],
        "PDF 1.x / 2.0 textual subset",
        "Extracts selectable BT/ET text operators from uncompressed and FlateDecode streams, flags scanned/image-only PDFs cleanly, and never executes PDF JavaScript.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => PdfDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var rawMemory = await input.ReadBoundedBytesAsync(options.MaxInputBytes, cancellationToken).ConfigureAwait(false);
        var bytes = rawMemory.Span;
        var diagnostics = new List<Diagnostic>();
        var losses = new List<LossItem>();

        if (!HasPdfHeader(bytes))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InvalidSyntax,
                DiagnosticSeverity.Error,
                "Input does not begin with a valid %PDF- header."));
            return new FormatReadResult(null, diagnostics);
        }

        var latin1 = Encoding.Latin1.GetString(bytes);
        if (latin1.Contains("/JavaScript", StringComparison.Ordinal) || latin1.Contains("/JS ", StringComparison.Ordinal))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.ActiveContentIgnored,
                DiagnosticSeverity.Info,
                "Ignored PDF JavaScript actions; PDF active content is never executed."));
            losses.Add(new LossItem("PdfJavaScript", "Embedded PDF JavaScript actions are ignored.", 1));
        }

        var pageCount = Math.Max(1, PageObjectRegex().Count(latin1));
        var blocks = ExtractTextBlocksFromStreams(bytes, latin1, cancellationToken);

        if (blocks.Count == 0)
        {
            losses.Add(new LossItem(
                "ScannedOrNonSelectablePdf",
                "No selectable text operators were extracted; the PDF may be scanned/image-only or use custom CMap/compressed object streams.",
                pageCount));
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InformationLossDetected,
                DiagnosticSeverity.Warning,
                "No selectable text found in PDF. Scanned PDFs require an external OCR pipeline."));
        }

        var title = ExtractInfoString(latin1, "Title");
        var author = ExtractInfoString(latin1, "Author");
        var metadata = new DocumentMetadata(title, author, sourceFormat: PdfDescriptor.Id);
        return new FormatReadResult(new Document(blocks, metadata), diagnostics, losses);
    }

    private static bool HasPdfHeader(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 5 &&
        bytes[0] == (byte)'%' &&
        bytes[1] == (byte)'P' &&
        bytes[2] == (byte)'D' &&
        bytes[3] == (byte)'F' &&
        bytes[4] == (byte)'-';

    private static string? ExtractInfoString(string latin1, string key)
    {
        var pattern = string.Concat("/", key, @"\s*\(([^)]*)\)");
        var match = Regex.Match(latin1, pattern, RegexOptions.CultureInvariant);
        return match.Success ? UnescapePdfLiteral(match.Groups[1].Value) : null;
    }

    private static List<BlockNode> ExtractTextBlocksFromStreams(
        ReadOnlySpan<byte> rawBytes,
        string latin1,
        CancellationToken cancellationToken)
    {
        var blocks = new List<BlockNode>();
        var matches = StreamBlockRegex().Matches(latin1);
        var streamIndex = 0;

        foreach (Match match in matches)
        {
            ProcessStreamMatch(match, rawBytes, blocks, ref streamIndex, cancellationToken);
        }

        return blocks;
    }

    private static void ProcessStreamMatch(
        Match match,
        ReadOnlySpan<byte> rawBytes,
        List<BlockNode> blocks,
        ref int streamIndex,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dict = match.Groups["dict"].Value;
        var start = match.Groups["data"].Index;
        var len = match.Groups["data"].Length;
        if (start < 0 || start + len > rawBytes.Length)
        {
            return;
        }

        var slice = rawBytes.Slice(start, len);
        var decodedText = dict.Contains("/FlateDecode", StringComparison.Ordinal)
            ? TryDecompressFlate(slice)
            : Encoding.Latin1.GetString(slice);

        if (string.IsNullOrEmpty(decodedText))
        {
            return;
        }

        var pageLines = ExtractTextOperators(decodedText);
        if (pageLines.Count == 0)
        {
            return;
        }

        streamIndex++;
        blocks.Add(BuildTextStreamSection(pageLines, streamIndex));
    }

    private static SectionNode BuildTextStreamSection(List<string> pageLines, int streamIndex)
    {
        var sectionChildren = new List<BlockNode>(pageLines.Count);
        for (var i = 0; i < pageLines.Count; i++)
        {
            sectionChildren.Add(new ParagraphNode([new TextRunNode(pageLines[i])]));
        }

        return new SectionNode(sectionChildren, $"Text Stream {streamIndex.ToString(CultureInfo.InvariantCulture)}");
    }

    private static string? TryDecompressFlate(ReadOnlySpan<byte> compressed)
    {
        var trimmed = compressed.TrimStart((byte)'\r').TrimStart((byte)'\n');
        using var input = new MemoryStream(trimmed.ToArray(), writable: false);
        using var output = new MemoryStream();
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);

        var buffer = new byte[4096];
        var total = 0;
        var completed = false;
        while (TryReadAndAppendZlibChunk(zlib, buffer, output, ref total, out completed))
        {
        }

        return completed ? Encoding.Latin1.GetString(output.ToArray()) : null;
    }

    private static bool TryReadAndAppendZlibChunk(
        ZLibStream zlib,
        byte[] buffer,
        MemoryStream output,
        ref int total,
        out bool completed)
    {
        completed = false;
        if (!TryReadZlibChunk(zlib, buffer, out var read))
        {
            return false;
        }

        if (read == 0)
        {
            completed = true;
            return false;
        }

        total += read;
        if (total > MaxDecompressedStreamBytes)
        {
            return false;
        }

        output.Write(buffer, 0, read);
        return true;
    }

    private static bool TryReadZlibChunk(ZLibStream zlib, byte[] buffer, out int bytesRead)
    {
        try
        {
            bytesRead = zlib.Read(buffer, 0, buffer.Length);
            return true;
        }
        catch (InvalidDataException)
        {
            bytesRead = 0;
            return false;
        }
    }

    private static List<string> ExtractTextOperators(string streamText)
    {
        var results = new List<string>();
        foreach (Match btMatch in BtEtRegex().Matches(streamText))
        {
            ProcessBtMatch(btMatch.Groups[1].Value, results);
        }

        return results;
    }

    private static void ProcessBtMatch(string body, List<string> results)
    {
        var lineBuilder = new StringBuilder();
        foreach (Match op in TextOperatorRegex().Matches(body))
        {
            ProcessTextOperator(op, lineBuilder, results);
        }

        FlushPendingLine(lineBuilder, results);
    }

    private static void ProcessTextOperator(Match op, StringBuilder lineBuilder, List<string> results)
    {
        if (op.Groups["single"].Success)
        {
            lineBuilder.Append(UnescapePdfLiteral(op.Groups["single"].Value));
            return;
        }

        if (op.Groups["array"].Success)
        {
            AppendArrayStrings(op.Groups["array"].Value, lineBuilder);
            return;
        }

        if (op.Groups["newline"].Success)
        {
            FlushPendingLine(lineBuilder, results);
        }
    }

    private static void AppendArrayStrings(string arrayContent, StringBuilder lineBuilder)
    {
        foreach (Match seg in ArrayStringRegex().Matches(arrayContent))
        {
            lineBuilder.Append(UnescapePdfLiteral(seg.Groups[1].Value));
        }
    }

    private static void FlushPendingLine(StringBuilder lineBuilder, List<string> results)
    {
        if (lineBuilder.Length == 0)
        {
            return;
        }

        var text = lineBuilder.ToString().Trim();
        if (text.Length > 0)
        {
            results.Add(text);
        }

        lineBuilder.Clear();
    }

    private static string UnescapePdfLiteral(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            AppendUnescapedPdfChar(raw, ref i, sb);
        }

        return sb.ToString();
    }

    private static void AppendUnescapedPdfChar(string raw, ref int index, StringBuilder sb)
    {
        if (raw[index] != '\\' || index + 1 >= raw.Length)
        {
            sb.Append(raw[index]);
            return;
        }

        index++;
        sb.Append(raw[index] switch
        {
            'n' => '\n',
            'r' => '\r',
            't' => '\t',
            'b' => '\b',
            'f' => '\f',
            '(' => '(',
            ')' => ')',
            '\\' => '\\',
            _ => raw[index]
        });
    }

    [GeneratedRegex(@"/Type\s*/Page\b")]
    private static partial Regex PageObjectRegex();

    [GeneratedRegex(@"<<(?<dict>.*?)>>\s*stream(?:\r\n|\r|\n)(?<data>.*?)(?:\r\n|\r|\n)endstream", RegexOptions.Singleline)]
    private static partial Regex StreamBlockRegex();

    [GeneratedRegex(@"\bBT\b(.*?)\bET\b", RegexOptions.Singleline)]
    private static partial Regex BtEtRegex();

    [GeneratedRegex(@"\((?<single>(?:\\.|[^\\)])*)\)\s*(?:Tj|'|""\s*)|\[(?<array>.*?)\]\s*TJ|(?<newline>\bT\*|\bTD\b|\bTd\b)", RegexOptions.Singleline)]
    private static partial Regex TextOperatorRegex();

    [GeneratedRegex(@"\(((?:\\.|[^\\)])*)\)")]
    private static partial Regex ArrayStringRegex();
}
