using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Ini;

/// <summary>Serializes structured documents to INI configuration text.</summary>
public sealed class IniFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => IniFormatReader.IniDescriptor;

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
        WriteStructuredObject(sb, document.StructuredData);

        var text = sb.ToString().TrimEnd();
        var bytes = output.Encoding.GetBytes(text);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, text);
    }

    private static void WriteStructuredObject(StringBuilder sb, StructuredValue? data)
    {
        if (data is not { Kind: StructuredValueKind.Mapping } obj)
        {
            return;
        }

        for (var i = 0; i < obj.ObjectEntries.Count; i++)
        {
            WriteEntry(sb, obj.ObjectEntries[i].Key, obj.ObjectEntries[i].Value);
        }
    }

    private static void WriteEntry(StringBuilder sb, string key, StructuredValue value)
    {
        if (value.Kind == StructuredValueKind.Mapping)
        {
            WriteSection(sb, key, value);
            return;
        }

        sb.Append(key).Append(" = ").AppendLine(value.RawScalar ?? string.Empty);
    }

    private static void WriteSection(StringBuilder sb, string sectionName, StructuredValue sectionValue)
    {
        sb.Append('[').Append(sectionName).AppendLine("]");
        for (var j = 0; j < sectionValue.ObjectEntries.Count; j++)
        {
            var child = sectionValue.ObjectEntries[j];
            sb.Append(child.Key).Append(" = ").AppendLine(child.Value.RawScalar ?? string.Empty);
        }

        sb.AppendLine();
    }
}
