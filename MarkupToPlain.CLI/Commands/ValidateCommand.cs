using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.CLI.IO;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.CLI.Commands;

internal static class ValidateCommand
{
    private static readonly CompositeFormat StatusLineFormat = CompositeFormat.Parse("{0}: {1}");
    private static readonly CompositeFormat DiagnosticLineFormat = CompositeFormat.Parse("  [{0}] {1}: {2}");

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
            await context.Error.WriteLineAsync(UiText.ValidateRequiresInputError.AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.InvalidUsage;
        }

        var options = cli.ToConversionOptions();
        FormatIdentifier? declared = string.IsNullOrWhiteSpace(cli.FromFormat) ? null : new FormatIdentifier(cli.FromFormat);

        var anyError = false;
        foreach (var item in resolved)
        {
            var hasErrors = await ValidateSingleItemAsync(item, cli, context, declared, options, cancellationToken).ConfigureAwait(false);
            anyError |= hasErrors;
        }

        return anyError ? CliExitCodes.ValidationOrLossFailure : CliExitCodes.Success;
    }

    private static async Task<bool> ValidateSingleItemAsync(
        ResolvedInput item,
        CliOptions cli,
        CliContext context,
        FormatIdentifier? declared,
        Core.Conversion.ConversionOptions options,
        CancellationToken cancellationToken)
    {
        using var owned = item.IsStandardInput ? null : File.OpenRead(item.FilePath!);
        using var input = item.IsStandardInput
            ? FormatInput.FromText(await context.Input.ReadToEndAsync(cancellationToken).ConfigureAwait(false), declared)
            : new FormatInput(owned!, item.FilePath, declaredFormat: declared, leaveOpen: true);

        var diagnostics = await context.Engine.ValidateAsync(input, options, cancellationToken).ConfigureAwait(false);
        var hasErrors = diagnostics.Any(static d => d.Severity == DiagnosticSeverity.Error);
        await WriteValidationResultAsync(cli, context, item.SourceIdentifier, hasErrors, diagnostics).ConfigureAwait(false);
        return hasErrors;
    }

    private static async Task WriteValidationResultAsync(
        CliOptions cli,
        CliContext context,
        string sourceIdentifier,
        bool hasErrors,
        System.Collections.Generic.IReadOnlyList<Diagnostic> diagnostics)
    {
        if (cli.Json)
        {
            var payload = new
            {
                input = sourceIdentifier,
                valid = !hasErrors,
                diagnostics = diagnostics.Select(static d => new { d.Code, severity = d.Severity.ToString(), d.Message })
            };
            await context.Output.WriteLineAsync(JsonSerializer.Serialize(payload, JsonOptions)).ConfigureAwait(false);
            return;
        }

        var statusText = hasErrors ? UiText.ValidateStatusInvalid : UiText.ValidateStatusValid;
        await context.Output.WriteLineAsync(string.Format(CultureInfo.CurrentCulture, StatusLineFormat, statusText, sourceIdentifier)).ConfigureAwait(false);
        for (var i = 0; i < diagnostics.Count; i++)
        {
            var diag = diagnostics[i];
            await context.Output.WriteLineAsync(string.Format(CultureInfo.CurrentCulture, DiagnosticLineFormat, diag.Code, diag.Severity, diag.Message)).ConfigureAwait(false);
        }
    }
}
