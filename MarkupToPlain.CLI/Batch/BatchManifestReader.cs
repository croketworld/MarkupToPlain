using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MarkupToPlain.CLI.Batch;

internal static class BatchManifestReader
{
    private const int MinConcurrency = 1;
    private const int MaxConcurrency = 32;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    public static async Task<(BatchManifest? Manifest, IReadOnlyList<string> Errors)> LoadAndValidateAsync(
        string manifestPath,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestPath);
        var errors = new List<string>();

        if (!File.Exists(manifestPath))
        {
            errors.Add(UiText.Format(UiText.BatchManifestNotFound, manifestPath));
            return (null, errors);
        }

        var json = await File.ReadAllTextAsync(manifestPath, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
        var manifest = TryDeserialize(json, errors);
        if (manifest is null)
        {
            return (null, errors);
        }

        ValidateManifest(manifest, manifestPath, errors);
        return errors.Count == 0 ? (manifest, errors) : (null, errors);
    }

    private static BatchManifest? TryDeserialize(string json, List<string> errors)
    {
        BatchManifest? result;
        try
        {
            result = JsonSerializer.Deserialize<BatchManifest>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            errors.Add(UiText.Format(UiText.BatchInvalidManifestJson, ex.Message));
            return null;
        }

        if (result is null)
        {
            errors.Add(UiText.BatchNullManifest);
        }

        return result;
    }

    private static void ValidateManifest(BatchManifest manifest, string manifestPath, List<string> errors)
    {
        if (!string.Equals(manifest.Version, BatchManifest.SupportedVersion, StringComparison.Ordinal))
        {
            errors.Add(UiText.Format(UiText.BatchUnsupportedVersion, manifest.Version, BatchManifest.SupportedVersion));
        }

        if (manifest.MaxConcurrency is < MinConcurrency or > MaxConcurrency)
        {
            errors.Add(UiText.Format(
                UiText.BatchInvalidMaxConcurrency,
                manifest.MaxConcurrency.ToString(CultureInfo.InvariantCulture),
                MinConcurrency.ToString(CultureInfo.InvariantCulture),
                MaxConcurrency.ToString(CultureInfo.InvariantCulture)));
        }

        if (manifest.Items.Count == 0)
        {
            errors.Add(UiText.BatchEmptyItems);
            return;
        }

        var baseDir = Path.GetDirectoryName(Path.GetFullPath(manifestPath)) ?? Environment.CurrentDirectory;
        var targetOutputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < manifest.Items.Count; i++)
        {
            var idx = i.ToString(CultureInfo.InvariantCulture);
            ValidateItem(manifest.Items[i], idx, baseDir, targetOutputs, errors);
        }
    }

    private static void ValidateItem(
        BatchManifestItem item,
        string idx,
        string baseDir,
        HashSet<string> targetOutputs,
        List<string> errors)
    {
        ValidateItemInput(item.Input, idx, baseDir, errors);

        if (string.IsNullOrWhiteSpace(item.To))
        {
            errors.Add(UiText.Format(UiText.BatchItemToRequired, idx));
        }

        ValidateItemOutput(item.Output, idx, baseDir, targetOutputs, errors);
    }

    private static void ValidateItemInput(string input, string idx, string baseDir, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            errors.Add(UiText.Format(UiText.BatchItemInputRequired, idx));
            return;
        }

        var fullInput = Path.GetFullPath(input, baseDir);
        if (!File.Exists(fullInput))
        {
            errors.Add(UiText.Format(UiText.BatchItemInputNotFound, idx, fullInput));
        }
    }

    private static void ValidateItemOutput(
        string output,
        string idx,
        string baseDir,
        HashSet<string> targetOutputs,
        List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            errors.Add(UiText.Format(UiText.BatchItemOutputRequired, idx));
            return;
        }

        var fullOutput = Path.GetFullPath(output, baseDir);
        if (!targetOutputs.Add(fullOutput))
        {
            errors.Add(UiText.Format(UiText.BatchItemDuplicateOutput, idx, fullOutput));
        }
    }
}
