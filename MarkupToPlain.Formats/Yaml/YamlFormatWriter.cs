using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MarkupToPlain.Formats.Yaml;

/// <summary>Serializes an intermediate <see cref="Document"/> into YAML 1.2.</summary>
public sealed class YamlFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => YamlFormatReader.YamlDescriptor;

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

        var root = document.StructuredData is not null
            ? ToYamlNode(document.StructuredData)
            : new YamlScalarNode(document.Metadata.Title ?? string.Empty);

        var yamlStream = new YamlStream(new YamlDocument(root));
        using var stringWriter = new StringWriter();
        yamlStream.Save(stringWriter, assignAnchors: false);

        var yaml = stringWriter.ToString().TrimEnd();
        var bytes = output.Encoding.GetBytes(yaml);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, yaml);
    }

    private static YamlNode ToYamlNode(StructuredValue value) =>
        value.Kind switch
        {
            StructuredValueKind.Null => new YamlScalarNode("null") { Style = ScalarStyle.Plain },
            StructuredValueKind.Boolean => new YamlScalarNode(value.BoolValue == true ? "true" : "false") { Style = ScalarStyle.Plain },
            StructuredValueKind.Number => new YamlScalarNode(value.RawScalar ?? "0") { Style = ScalarStyle.Plain },
            StructuredValueKind.Text => new YamlScalarNode(value.RawScalar ?? string.Empty),
            StructuredValueKind.Array => BuildSequence(value),
            StructuredValueKind.Mapping => BuildMapping(value),
            _ => new YamlScalarNode(string.Empty)
        };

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
            map.Add(new YamlScalarNode(entry.Key), ToYamlNode(entry.Value));
        }

        return map;
    }
}
