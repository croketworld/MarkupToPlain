using System.Text.Json.Serialization;
using MarkupToPlain.Core.Conversion;

namespace MarkupToPlain.CLI.Batch;

internal sealed class BatchManifestItem
{
    private const string DefaultTargetFormat = "TXT";

    [JsonPropertyName("input")]
    public string Input { get; init; } = string.Empty;

    [JsonPropertyName("from")]
    public string? From { get; init; }

    [JsonPropertyName("to")]
    public string To { get; init; } = DefaultTargetFormat;

    [JsonPropertyName("output")]
    public string Output { get; init; } = string.Empty;

    [JsonPropertyName("profile")]
    public string Profile { get; init; } = nameof(ConversionProfile.Readable);

    [JsonPropertyName("lossPolicy")]
    public string LossPolicy { get; init; } = nameof(Core.Conversion.LossPolicy.Warn);

    [JsonPropertyName("overwrite")]
    public bool Overwrite { get; init; }
}
