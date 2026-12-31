using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.CLI.Batch;
using MarkupToPlain.CLI.IO;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.CLI.Commands;

internal static class BatchCommand
{
    private const int ExpectedManifestInputs = 1;
    private const int FileStreamBufferSize = 8192;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static async Task<int> ExecuteAsync(
        CliOptions cli,
        CliContext context,
        CancellationToken cancellationToken)
    {
        if (cli.Inputs.Count != ExpectedManifestInputs)
        {
            await context.Error.WriteLineAsync(UiText.BatchUsageError.AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.InvalidUsage;
        }

        var manifestPath = Path.GetFullPath(cli.Inputs[0]);
        var (manifest, validationErrors) = await BatchManifestReader
            .LoadAndValidateAsync(manifestPath, cancellationToken)
            .ConfigureAwait(false);

        if (manifest is null)
        {
            await WriteValidationErrorsAsync(context, validationErrors).ConfigureAwait(false);
            return CliExitCodes.ValidationOrLossFailure;
        }

        var ordered = await ExecuteBatchAsync(manifest, manifestPath, cli, context, cancellationToken).ConfigureAwait(false);
        var anyFailure = ordered.Any(static r => r.Status is not (ConversionStatus.Succeeded or ConversionStatus.SucceededWithWarnings));

        await WriteBatchReportAsync(cli, context, ordered).ConfigureAwait(false);
        return anyFailure ? CliExitCodes.RuntimeError : CliExitCodes.Success;
    }

    private static async Task<(int Index, string Input, string Output, ConversionStatus Status, string? Error)[]> ExecuteBatchAsync(
        BatchManifest manifest,
        string manifestPath,
        CliOptions cli,
        CliContext context,
        CancellationToken cancellationToken)
    {
        var baseDir = Path.GetDirectoryName(manifestPath) ?? Environment.CurrentDirectory;
        var results = new ConcurrentBag<(int Index, string Input, string Output, ConversionStatus Status, string? Error)>();
        var indexedItems = manifest.Items.Select(static (item, index) => (item, index));
        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = manifest.MaxConcurrency,
            CancellationToken = cancellationToken
        };

        await Parallel.ForEachAsync(
            indexedItems,
            parallelOptions,
            (entry, token) => ProcessBatchItemAsync(entry.item, entry.index, baseDir, cli, context, results, token)).ConfigureAwait(false);

        return [.. results.OrderBy(static r => r.Index)];
    }

    private static async Task WriteValidationErrorsAsync(
        CliContext context,
        IReadOnlyList<string> validationErrors)
    {
        for (var i = 0; i < validationErrors.Count; i++)
        {
            await context.Error.WriteLineAsync(validationErrors[i]).ConfigureAwait(false);
        }
    }

    private static async Task WriteBatchReportAsync(
        CliOptions cli,
        CliContext context,
        (int Index, string Input, string Output, ConversionStatus Status, string? Error)[] ordered)
    {
        if (cli.Json)
        {
            var payload = ordered.Select(r => new
            {
                r.Input,
                r.Output,
                status = r.Status.ToString(),
                dryRun = cli.DryRun,
                r.Error
            });
            await context.Output.WriteLineAsync(JsonSerializer.Serialize(payload, JsonOptions)).ConfigureAwait(false);
            return;
        }

        if (cli.Silent)
        {
            return;
        }

        for (var i = 0; i < ordered.Length; i++)
        {
            await WriteBatchItemStatusAsync(context, ordered[i]).ConfigureAwait(false);
        }
    }

    private static async Task WriteBatchItemStatusAsync(
        CliContext context,
        (int Index, string Input, string Output, ConversionStatus Status, string? Error) item)
    {
        if (item.Status is ConversionStatus.Succeeded or ConversionStatus.SucceededWithWarnings)
        {
            await context.Output.WriteLineAsync(string.Concat(UiText.SuccessPrefix, item.Input, UiText.SuccessSeparator, item.Output)).ConfigureAwait(false);
            return;
        }

        await context.Error.WriteLineAsync(string.Concat(item.Input, UiText.ErrorSeparator, item.Error ?? UiText.BatchConversionFailed)).ConfigureAwait(false);
    }

    private static async ValueTask ProcessBatchItemAsync(
        BatchManifestItem item,
        int index,
        string baseDir,
        CliOptions cli,
        CliContext context,
        ConcurrentBag<(int Index, string Input, string Output, ConversionStatus Status, string? Error)> results,
        CancellationToken cancellationToken)
    {
        var inputPath = Path.GetFullPath(item.Input, baseDir);
        var outputPath = Path.GetFullPath(item.Output, baseDir);
        if (!item.Overwrite && !cli.Overwrite && File.Exists(outputPath))
        {
            results.Add((index, inputPath, outputPath, ConversionStatus.Failed, UiText.BatchOutputExistsError));
            return;
        }

        var options = new ConversionOptions
        {
            TextProfile = item.Profile,
            LossPolicy = CliOptions.TryParseLossPolicy(item.LossPolicy, out var parsed) ? parsed : LossPolicy.Warn
        };

        FormatIdentifier? fromId = string.IsNullOrWhiteSpace(item.From) ? null : new FormatIdentifier(item.From);
        using var stream = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read, FileStreamBufferSize, useAsync: true);
        using var formatInput = new FormatInput(stream, inputPath, declaredFormat: fromId, leaveOpen: true);

        var convResult = await context.Engine
            .ConvertAsync(formatInput, new FormatIdentifier(item.To), options, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        convResult = UnreadablePdf.Reject(convResult, options.LossPolicy);

        var errorMsg = await PersistOrExtractErrorAsync(outputPath, convResult, cli.DryRun, cancellationToken).ConfigureAwait(false);
        var finalStatus = errorMsg is null ? convResult.Status : ConversionStatus.Failed;
        results.Add((index, inputPath, outputPath, finalStatus, errorMsg));
    }

    private static async Task<string?> PersistOrExtractErrorAsync(
        string outputPath,
        ConversionResult convResult,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        if (!convResult.Succeeded)
        {
            return convResult.Diagnostics.Count > 0 ? convResult.Diagnostics[0].Message : convResult.Status.ToString();
        }

        if (dryRun)
        {
            return null;
        }

        var writeErr = await OutputResolver.WriteAtomicAsync(outputPath, convResult, cancellationToken).ConfigureAwait(false);
        return writeErr?.Message;
    }
}
