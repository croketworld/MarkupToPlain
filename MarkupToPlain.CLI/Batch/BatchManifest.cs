using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MarkupToPlain.CLI.Batch;

internal sealed class BatchManifest
{
    public const string SupportedVersion = "1.0";

    [JsonPropertyName("version")]
    public string Version { get; init; } = SupportedVersion;

    [JsonPropertyName("maxConcurrency")]
    public int MaxConcurrency { get; init; } = 4;

    [JsonPropertyName("items")]
    public IReadOnlyList<BatchManifestItem> Items { get; init; } = Array.Empty<BatchManifestItem>();
}
