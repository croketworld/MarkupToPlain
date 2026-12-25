using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Properties;

/// <summary>Serializes flat key/value structured documents to Java <c>.properties</c> format.</summary>
public sealed partial class PropertiesFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => PropertiesFormatReader.PropertiesDescriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        return new LossReport([.. StructuredData.EstimateTextLoss(document)]);
    }

    /// <inheritdoc />
    public async Task<FormatWriteResult> WriteAsync(
        Document document,
        FormatOutput output,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var sb = new StringBuilder();
        foreach (var entry in StructuredData.Flatten(string.Empty, StructuredData.Get(document)))
        {
            sb.Append(EscapeKey(entry.Key)).Append('=').Append(EscapeValue(entry.Value.RawScalar ?? string.Empty)).Append('\n');
        }

        var text = sb.ToString().TrimEnd('\n');        var bytes = output.Encoding.GetBytes(text);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, text);
    }

    /// <summary>In a name, a space or a sign would end it; in a value, only the spaces at the start are lost.</summary>
    private static string EscapeKey(string key) => KeyPattern().Replace(Escape(key), @"\$0");

    private static string EscapeValue(string value) => value.StartsWith(' ', StringComparison.Ordinal) ? "\\" + Escape(value) : Escape(value);

    [GeneratedRegex("[ =:]|^[#!]", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
    private static string Escape(string input) =>
        input.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal);
}
