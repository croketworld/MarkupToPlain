using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.CLI.IO;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.CLI.Commands;

internal static class InspectCommand
{
    private const string EmptyValuePlaceholder = "-";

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
        var resolved = InputResolver.Resolve(cli.Inputs, cli.Includes, cli.Excludes, out var missing);
        if (missing.Count > 0 || resolved.Count == 0)
        {
            await context.Error.WriteLineAsync(UiText.InspectRequiresInputError.AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.InvalidUsage;
        }

        var item = resolved[0];
        FormatIdentifier? declared = string.IsNullOrWhiteSpace(cli.FromFormat) ? null : new FormatIdentifier(cli.FromFormat);

        using var ownedStream = item.IsStandardInput ? null : File.OpenRead(item.FilePath!);
        using var input = item.IsStandardInput
            ? FormatInput.FromText(await context.Input.ReadToEndAsync(cancellationToken).ConfigureAwait(false), declared)
            : new FormatInput(ownedStream!, item.FilePath, declaredFormat: declared, leaveOpen: true);

        var detection = await context.Engine.DetectAsync(input, cancellationToken).ConfigureAwait(false);
        var convOptions = cli.ToConversionOptions();
        IFormatReader? reader = detection.DetectedFormat is FormatIdentifier id ? context.Engine.Registry.GetReader(id) : null;
        var readResult = reader is not null
            ? await reader.ReadAsync(input, convOptions, cancellationToken).ConfigureAwait(false)
            : null;

        if (cli.Json)
        {
            var payload = new
            {
                input = item.SourceIdentifier,
                detectedFormat = detection.DetectedFormat?.Value,
                confidence = detection.Confidence.ToString(),
                title = readResult?.Document?.Metadata.Title,
                author = readResult?.Document?.Metadata.Author,
                language = readResult?.Document?.Metadata.Language,
                blockCount = readResult?.Document?.Blocks.Count ?? 0,
                nodeCount = readResult?.Document?.CountTotalNodes() ?? 0,
                maxDepth = readResult?.Document?.ComputeMaxDepth() ?? 0,
                diagnostics = detection.Diagnostics.Concat(readResult?.Diagnostics ?? []).Select(static d => new { d.Code, severity = d.Severity.ToString(), d.Message })
            };
            await context.Output.WriteLineAsync(JsonSerializer.Serialize(payload, JsonOptions).AsMemory(), cancellationToken).ConfigureAwait(false);
            return detection.DetectedFormat is null ? CliExitCodes.ValidationOrLossFailure : CliExitCodes.Success;
        }

        await WriteTextInspectionAsync(context, item.SourceIdentifier, detection, readResult).ConfigureAwait(false);
        return detection.DetectedFormat is null ? CliExitCodes.ValidationOrLossFailure : CliExitCodes.Success;
    }

    private static async Task WriteTextInspectionAsync(
        CliContext context,
        string sourceIdentifier,
        FormatDetectionResult detection,
        FormatReadResult? readResult)
    {
        await context.Output.WriteLineAsync(UiText.Format(UiText.InspectInputLine, sourceIdentifier)).ConfigureAwait(false);
        await context.Output.WriteLineAsync(UiText.Format(UiText.InspectFormatLine, detection.DetectedFormat?.Value ?? UiText.InspectUnknownFormat, detection.Confidence)).ConfigureAwait(false);
        if (readResult?.Document is null)
        {
            return;
        }

        await context.Output.WriteLineAsync(UiText.Format(UiText.InspectTitleLine, readResult.Document.Metadata.Title ?? EmptyValuePlaceholder)).ConfigureAwait(false);
        var blocks = readResult.Document.Blocks.Count.ToString(CultureInfo.InvariantCulture);
        var nodes = readResult.Document.CountTotalNodes().ToString(CultureInfo.InvariantCulture);
        var depth = readResult.Document.ComputeMaxDepth().ToString(CultureInfo.InvariantCulture);
        await context.Output.WriteLineAsync(UiText.Format(UiText.InspectMetricsLine, blocks, nodes, depth)).ConfigureAwait(false);
    }
}
