using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Pdf;

/// <summary>Recovers the text of damaged PDF files whose structure cannot be followed.</summary>
internal static partial class PdfTextScanner
{
    private const int MaxDecompressedStreamBytes = 4 * 1024 * 1024;

    public static List<BlockNode> Scan(
        ReadOnlySpan<byte> rawBytes,
        string latin1,
        CancellationToken cancellationToken)
    {
        var blocks = new List<BlockNode>();
        var matches = StreamBlockRegex().Matches(latin1);

        foreach (Match match in matches)
        {
            ProcessStreamMatch(match, rawBytes, blocks, cancellationToken);
        }

        return blocks;
    }

    private static void ProcessStreamMatch(
        Match match,
        ReadOnlySpan<byte> rawBytes,
        List<BlockNode> blocks,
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

        blocks.AddRange(pageLines.Select(static line => new ParagraphNode([new TextRunNode(line)])));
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

    [GeneratedRegex(@"<<(?<dict>.*?)>>\s*stream(?:\r\n|\r|\n)(?<data>.*?)(?:\r\n|\r|\n)endstream", RegexOptions.Singleline)]
    private static partial Regex StreamBlockRegex();

    [GeneratedRegex(@"\bBT\b(.*?)\bET\b", RegexOptions.Singleline)]
    private static partial Regex BtEtRegex();

    [GeneratedRegex(@"\((?<single>(?:\\.|[^\\)])*)\)\s*(?:Tj|'|""\s*)|\[(?<array>.*?)\]\s*TJ|(?<newline>\bT\*|\bTD\b|\bTd\b)", RegexOptions.Singleline)]
    private static partial Regex TextOperatorRegex();

    [GeneratedRegex(@"\(((?:\\.|[^\\)])*)\)")]
    private static partial Regex ArrayStringRegex();
}
