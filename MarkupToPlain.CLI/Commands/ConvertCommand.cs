using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.CLI.IO;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.CLI.Commands;

internal static class ConvertCommand
{
    private const string DefaultTargetFormatName = "TXT";
    private const string ExtensionSeparator = ".";
    private const string StandardOutputPlaceholder = "<stdout>";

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
        ArgumentNullException.ThrowIfNull(cli);
        ArgumentNullException.ThrowIfNull(context);

        var targetFormatName = string.Equals(cli.Command, CliOptions.CommandClean, StringComparison.Ordinal) && string.IsNullOrWhiteSpace(cli.ToFormat)
            ? DefaultTargetFormatName
            : cli.ToFormat ?? DefaultTargetFormatName;

        var targetFormatId = context.Engine.Registry.ResolveTarget(targetFormatName);
        var targetDescriptor = context.Engine.Registry.GetDescriptor(targetFormatId);
        var targetExtension = targetDescriptor is not null && targetDescriptor.Extensions.Count > 0
            ? targetDescriptor.Extensions[0]
            : string.Concat(ExtensionSeparator, targetFormatId.Value);

        var conversionOptions = cli.ToConversionOptions();
        if (!await TryValidateOptionsAsync(conversionOptions, context).ConfigureAwait(false))
        {
            return CliExitCodes.InvalidUsage;
        }

        var resolvedInputs = InputResolver.Resolve(cli.Inputs, cli.Includes, cli.Excludes, out var missingInputs);
        if (missingInputs.Count > 0)
        {
            await WriteMissingInputsAsync(context, missingInputs).ConfigureAwait(false);
            return CliExitCodes.RuntimeError;
        }

        if (resolvedInputs.Count == 0)
        {
            await context.Error.WriteLineAsync(UiText.NoMatchingInputsError.AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.InvalidUsage;
        }

        var targets = BuildTargetPaths(resolvedInputs, cli.Output, targetExtension);
        var allowOverwrite = cli.Overwrite || cli.IsLegacyInvocation;
        if (OutputResolver.HasCollisions(targets, allowOverwrite, out var conflictPath))
        {
            await context.Error.WriteLineAsync(UiText.Format(UiText.OutputCollisionError, conflictPath).AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.RuntimeError;
        }

        return await ProcessAllItemsAsync(resolvedInputs, targets, cli, targetFormatId, conversionOptions, context, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> TryValidateOptionsAsync(ConversionOptions conversionOptions, CliContext context)
    {
        try
        {
            conversionOptions.Validate();
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            await context.Error.WriteLineAsync(ex.Message).ConfigureAwait(false);
            return false;
        }
    }

    private static async Task<int> ProcessAllItemsAsync(
        IReadOnlyList<ResolvedInput> resolvedInputs,
        string?[] targets,
        CliOptions cli,
        FormatIdentifier targetFormatId,
        ConversionOptions conversionOptions,
        CliContext context,
        CancellationToken cancellationToken)
    {
        var reports = new List<object>();
        var exitCode = CliExitCodes.Success;
        for (var i = 0; i < resolvedInputs.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            exitCode = await ProcessSingleItemAsync(resolvedInputs[i], targets[i], cli, targetFormatId, conversionOptions, context, reports, exitCode, cancellationToken).ConfigureAwait(false);
        }

        if (cli.Json)
        {
            await context.Output.WriteLineAsync(JsonSerializer.Serialize(reports, JsonOptions).AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        return exitCode;
    }

    private static async Task WriteMissingInputsAsync(CliContext context, IReadOnlyList<string> missingInputs)
    {
        for (var i = 0; i < missingInputs.Count; i++)
        {
            await context.Error.WriteLineAsync(UiText.Format(UiText.InputNotFoundError, missingInputs[i])).ConfigureAwait(false);
        }
    }

    private static string?[] BuildTargetPaths(IReadOnlyList<ResolvedInput> resolvedInputs, string? outputOption, string targetExtension)
    {
        var multiple = resolvedInputs.Count > 1;
        var targets = new string?[resolvedInputs.Count];
        for (var i = 0; i < resolvedInputs.Count; i++)
        {
            targets[i] = OutputResolver.ResolveTargetFilePath(resolvedInputs[i], outputOption, targetExtension, multiple);
        }

        return OutputResolver.SeparateSameNames(resolvedInputs, targets);
    }

    private static async Task<int> ProcessSingleItemAsync(
        ResolvedInput item,
        string? targetPath,
        CliOptions cli,
        FormatIdentifier targetFormatId,
        ConversionOptions conversionOptions,
        CliContext context,
        List<object> reports,
        int exitCode,
        CancellationToken cancellationToken)
    {
        var result = await ConvertSingleAsync(item, cli.FromFormat, targetFormatId, conversionOptions, context, cancellationToken).ConfigureAwait(false);
        exitCode = UpdateExitCode(exitCode, result);
        exitCode = await EmitConversionOutcomeAsync(item, targetPath, cli, result, context, exitCode, cancellationToken).ConfigureAwait(false);

        if (cli.Json)
        {
            reports.Add(BuildJsonReport(item, targetPath, cli.DryRun, result));
        }

        return exitCode;
    }

    private static int UpdateExitCode(int current, ConversionResult result)
    {
        if (result.Status == ConversionStatus.RejectedByPolicy)
        {
            return Math.Max(current, CliExitCodes.ValidationOrLossFailure);
        }

        return result.Succeeded ? current : Math.Max(current, CliExitCodes.RuntimeError);
    }

    private static async Task<int> EmitConversionOutcomeAsync(
        ResolvedInput item,
        string? targetPath,
        CliOptions cli,
        ConversionResult result,
        CliContext context,
        int exitCode,
        CancellationToken cancellationToken)
    {
        if (!result.Succeeded)
        {
            await WriteFailureDiagnosticsIfVisibleAsync(item, cli, result, context).ConfigureAwait(false);
            return exitCode;
        }

        if (!cli.Silent && !cli.Json)
        {
            await WriteDiagnosticsAsync(item, result, DiagnosticSeverity.Warning, context).ConfigureAwait(false);
            await WriteOmittedContentAsync(item, cli, result, context).ConfigureAwait(false);
        }

        if (cli.DryRun)
        {
            await WriteDryRunIfVisibleAsync(item, targetPath, cli, context).ConfigureAwait(false);
            return exitCode;
        }

        if (targetPath is null)
        {
            await WriteToStandardOutputAsync(result, context, cancellationToken).ConfigureAwait(false);
            return exitCode;
        }

        return await WriteTargetFileOutcomeAsync(item, targetPath, cli, result, context, exitCode, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> WriteTargetFileOutcomeAsync(
        ResolvedInput item,
        string targetPath,
        CliOptions cli,
        ConversionResult result,
        CliContext context,
        int exitCode,
        CancellationToken cancellationToken)
    {
        var writeError = await OutputResolver.WriteAtomicAsync(targetPath, result, cancellationToken).ConfigureAwait(false);
        if (writeError is not null)
        {
            await context.Error.WriteLineAsync(string.Concat(targetPath, UiText.ErrorSeparator, writeError.Message).AsMemory(), cancellationToken).ConfigureAwait(false);
            return Math.Max(exitCode, CliExitCodes.RuntimeError);
        }

        if (!cli.Silent && !cli.Json)
        {
            await context.Output.WriteLineAsync(string.Concat(UiText.SuccessPrefix, item.SourceIdentifier, UiText.SuccessSeparator, targetPath).AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        return exitCode;
    }

    private static async Task WriteDryRunIfVisibleAsync(ResolvedInput item, string? targetPath, CliOptions cli, CliContext context)
    {
        if (!cli.Silent && !cli.Json)
        {
            await context.Output.WriteLineAsync(UiText.Format(UiText.DryRunLine, item.SourceIdentifier, targetPath ?? StandardOutputPlaceholder)).ConfigureAwait(false);
        }
    }

    private static async Task WriteFailureDiagnosticsIfVisibleAsync(ResolvedInput item, CliOptions cli, ConversionResult result, CliContext context)
    {
        if (!cli.Json)
        {
            await WriteDiagnosticsAsync(item, result, DiagnosticSeverity.Error, context).ConfigureAwait(false);
        }
    }

    private static async Task WriteDiagnosticsAsync(ResolvedInput item, ConversionResult result, DiagnosticSeverity severity, CliContext context)
    {
        var messages = result.Diagnostics.Where(d => d.Severity == severity).ToArray();
        for (var d = 0; d < messages.Length; d++)
        {
            await context.Error.WriteLineAsync(string.Concat(item.SourceIdentifier, UiText.ErrorSeparator, messages[d].Message)).ConfigureAwait(false);
        }
    }

    private static async Task WriteOmittedContentAsync(ResolvedInput item, CliOptions cli, ConversionResult result, CliContext context)
    {
        if (cli.LossPolicy == LossPolicy.Allow)
        {
            return;
        }

        foreach (var line in OmittedContent.Describe(result.LossReport))
        {
            await context.Error.WriteLineAsync(string.Concat(item.SourceIdentifier, UiText.ErrorSeparator, line)).ConfigureAwait(false);
        }
    }

    private static object BuildJsonReport(ResolvedInput item, string? targetPath, bool dryRun, ConversionResult result) =>
        new
        {
            input = item.SourceIdentifier,
            output = targetPath ?? StandardOutputPlaceholder,
            status = result.Status.ToString(),
            sourceFormat = result.SourceFormat?.Value,
            targetFormat = result.TargetFormat?.Value,
            dryRun,
            losses = result.LossReport.Items.Select(static l => new { l.Feature, l.Reason, l.Occurrences }),
            diagnostics = result.Diagnostics.Select(static d => new { d.Code, severity = d.Severity.ToString(), d.Message })
        };

    private static async Task<ConversionResult> ConvertSingleAsync(
        ResolvedInput input,
        string? fromFormat,
        FormatIdentifier targetFormatId,
        ConversionOptions options,
        CliContext context,
        CancellationToken cancellationToken)
    {
        FormatIdentifier? declared = string.IsNullOrWhiteSpace(fromFormat) ? null : new FormatIdentifier(fromFormat);

        if (input.IsStandardInput)
        {
            var stdinText = await context.Input.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            using var memInput = FormatInput.FromText(stdinText, declared, null);
            return await context.Engine.ConvertAsync(memInput, targetFormatId, options, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        return await FileConversion.RunAsync(context.Engine, input.FilePath!, declared, targetFormatId, options, cancellationToken).ConfigureAwait(false);
    }

    private static async Task WriteToStandardOutputAsync(
        ConversionResult result,
        CliContext context,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(result.Content) || result.BinaryContent.Length == 0)
        {
            await context.Output.WriteAsync((result.Content ?? string.Empty).AsMemory(), cancellationToken).ConfigureAwait(false);
            return;
        }

        if (context.RawOutputStream is not null)
        {
            await context.RawOutputStream.WriteAsync(result.BinaryContent, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await context.Output.WriteAsync(Convert.ToBase64String(result.BinaryContent.Span).AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }
}
