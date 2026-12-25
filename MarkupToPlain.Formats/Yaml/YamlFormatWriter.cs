using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MarkupToPlain.Formats.Yaml;

/// <summary>Serializes an intermediate <see cref="Document"/> into YAML 1.2.</summary>
public sealed partial class YamlFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => YamlFormatReader.YamlDescriptor;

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

        var yamlStream = new YamlStream(new YamlDocument(ToYamlNode(StructuredData.Get(document))));
        using var stringWriter = new StringWriter { NewLine = "\n" };
        yamlStream.Save(stringWriter, assignAnchors: false);

        // The mark of the end of the file is only needed when other documents follow.
        var yaml = stringWriter.ToString().TrimEnd();
        yaml = yaml.EndsWith("\n...", StringComparison.Ordinal) ? yaml[..^4].TrimEnd() : yaml;        var bytes = output.Encoding.GetBytes(yaml);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, yaml);
    }

    private static YamlNode ToYamlNode(StructuredValue value) =>
        value.Kind switch
        {
            StructuredValueKind.Null => new YamlScalarNode("null") { Style = ScalarStyle.Plain },
            StructuredValueKind.Boolean => new YamlScalarNode(value.BoolValue == true ? "true" : "false") { Style = ScalarStyle.Plain },
            StructuredValueKind.Number => new YamlScalarNode(value.RawScalar ?? "0") { Style = ScalarStyle.Plain },
            StructuredValueKind.Text => ToScalar(value.RawScalar ?? string.Empty),
            StructuredValueKind.Array => BuildSequence(value),
            StructuredValueKind.Mapping => BuildMapping(value),
            _ => new YamlScalarNode(string.Empty)
        };

    /// <summary>Texts that would be read as a number, a date, or a yes or no go between quotes.</summary>
    private static YamlScalarNode ToScalar(string text)
    {
        var hasLines = text.Contains('\n', StringComparison.Ordinal);
        var style = hasLines && !char.IsWhiteSpace(text[0]) && !text.Contains('\r', StringComparison.Ordinal) ? ScalarStyle.Literal
            : hasLines ? ScalarStyle.DoubleQuoted
            : YamlFormatReader.ParsePlainScalar(text).Kind != StructuredValueKind.Text || AmbiguousPattern().IsMatch(text) ? ScalarStyle.SingleQuoted
            : ScalarStyle.Any;
        return new YamlScalarNode(text) { Style = style };
    }

    [GeneratedRegex(@"^(?:y|n|yes|no|on|off|<<|[-+.]?\d[\d_.:TtZz+eExXoO-]*|[-+]?\.(?:inf|nan))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AmbiguousPattern();

    private static YamlSequenceNode BuildSequence(StructuredValue value)
    {
        var seq = new YamlSequenceNode();
        for (var i = 0; i < value.ArrayItems.Count; i++)
        {
            seq.Add(ToYamlNode(value.ArrayItems[i]));
        }

        return seq;
    }

    private static YamlMappingNode BuildMapping(StructuredValue value)
    {
        var map = new YamlMappingNode();
        for (var i = 0; i < value.ObjectEntries.Count; i++)
        {
            var entry = value.ObjectEntries[i];
            map.Add(ToScalar(entry.Key), ToYamlNode(entry.Value));
        }

        return map;
    }
}
