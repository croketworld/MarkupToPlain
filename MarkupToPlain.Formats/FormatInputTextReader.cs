using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats;

internal static class FormatInputTextReader
{
    public static async Task<string> ReadTextAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var bytes = await input.ReadBoundedBytesAsync(options.MaxInputBytes, cancellationToken).ConfigureAwait(false);
        var encoding = input.Encoding ?? DetectBomEncoding(bytes.Span) ?? options.DefaultEncoding;
        return DecodeWithoutBom(bytes.Span, encoding);
    }

    private static Encoding? DetectBomEncoding(ReadOnlySpan<byte> span)
    {
        if (span.Length >= 3 && span[0] == 0xEF && span[1] == 0xBB && span[2] == 0xBF)
        {
            return Encoding.UTF8;
        }

        if (span.Length >= 4 && span[0] == 0xFF && span[1] == 0xFE && span[2] == 0x00 && span[3] == 0x00)
        {
            return Encoding.UTF32;
        }

        if (span.Length >= 2 && span[0] == 0xFF && span[1] == 0xFE)
        {
            return Encoding.Unicode;
        }

        if (span.Length >= 2 && span[0] == 0xFE && span[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode;
        }

        return null;
    }

    private static string DecodeWithoutBom(ReadOnlySpan<byte> span, Encoding encoding)
    {
        var preamble = encoding.Preamble;
        var data = preamble.Length > 0 && span.Length >= preamble.Length && span[..preamble.Length].SequenceEqual(preamble)
            ? span[preamble.Length..]
            : span;

        return encoding.GetString(data);
    }
}
