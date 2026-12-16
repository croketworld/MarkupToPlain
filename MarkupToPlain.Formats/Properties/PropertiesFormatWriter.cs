using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Properties;

/// <summary>Serializes flat key/value structured documents to Java <c>.properties</c> format.</summary>
public sealed class PropertiesFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => PropertiesFormatReader.PropertiesDescriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        return LossReport.Empty;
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
        if (document.StructuredData is { Kind: StructuredValueKind.Mapping } obj)
        {
            AppendStructuredObject(sb, obj);
        }

        var text = sb.ToString().TrimEnd();
        var bytes = output.Encoding.GetBytes(text);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, text);
    }

    private static void AppendStructuredObject(StringBuilder sb, StructuredValue obj)
    {
        for (var i = 0; i < obj.ObjectEntries.Count; i++)
        {
            var entry = obj.ObjectEntries[i];
            sb.Append(Escape(entry.Key)).Append('=').AppendLine(Escape(entry.Value.RawScalar ?? string.Empty));
        }
    }

    private static string Escape(string input) =>
        input.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal);
}
