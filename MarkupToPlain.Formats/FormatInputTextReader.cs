using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats;

internal static partial class FormatInputTextReader
{
    private const int DeclarationBytes = 2048;

    public static async Task<string> ReadTextAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var bytes = await input.ReadBoundedBytesAsync(options.MaxInputBytes, cancellationToken).ConfigureAwait(false);
        var encoding = input.Encoding ?? DetectBomEncoding(bytes.Span) ?? DetectDeclaredEncoding(bytes.Span, options.DefaultEncoding);
        return DecodeWithoutBom(bytes.Span, encoding);
    }

    /// <summary>
    /// Text that is not valid UTF-8 is read with the encoding that the XML or HTML itself declares or, without one, as Windows-1252,
    /// which is what older Windows programs write.
    /// </summary>
    private static Encoding DetectDeclaredEncoding(ReadOnlySpan<byte> span, Encoding defaultEncoding)
    {
        if (defaultEncoding.CodePage != Encoding.UTF8.CodePage || Utf8.IsValid(span))
        {
            return defaultEncoding;
        }

        var start = Encoding.Latin1.GetString(span[..Math.Min(span.Length, DeclarationBytes)]);
        var declared = DeclarationPattern().Match(start) is { Success: true } match ? match.Groups["name"].Value : "windows-1252";
        return Find(declared) ?? Find("windows-1252") ?? defaultEncoding;
    }

    private static Encoding? Find(string name)
    {
        try
        {
            // Browsers read "ISO-8859-1" as Windows-1252, and so do the files that declare it.
            var real = name.Equals("iso-8859-1", StringComparison.OrdinalIgnoreCase) || name.Equals("latin1", StringComparison.OrdinalIgnoreCase) ? "windows-1252" : name;
            return CodePagesEncodingProvider.Instance.GetEncoding(real) ?? Encoding.GetEncoding(real);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"(?:<\?xml[^>]*\sencoding\s*=\s*|<meta[^>]*\scharset\s*=\s*|<meta[^>]*charset=)[""']?(?<name>[\w-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex DeclarationPattern();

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
