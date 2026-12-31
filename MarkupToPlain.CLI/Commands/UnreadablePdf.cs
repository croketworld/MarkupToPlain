using System;
using System.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;

namespace MarkupToPlain.CLI.Commands;

/// <summary>Turns the empty result of a PDF without any selectable text into a failure, so that no empty file is written.</summary>
internal static class UnreadablePdf
{
    private const string LossFeature = "ScannedOrNonSelectablePdf";

    /// <summary>Returns a failed result when nothing could be read and the user has not accepted the loss.</summary>
    public static ConversionResult Reject(ConversionResult result, LossPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(result);
        return policy != LossPolicy.Allow && IsEmptyPdf(result)
            ? ConversionResult.Failure(
                // The reader says last that there is no text: that is the reason to show first.
                [.. result.Diagnostics.Select(AsError).Reverse().OrderByDescending(static d => d.Severity == DiagnosticSeverity.Error)],
                result.SourceFormat,
                result.TargetFormat,
                result.LossReport)
            : result;
    }

    private static bool IsEmptyPdf(ConversionResult result) =>
        result.Succeeded &&
        result.Document is { Blocks.Count: 0 } &&
        result.LossReport.Items.Any(static l => string.Equals(l.Feature, LossFeature, StringComparison.Ordinal));

    private static Diagnostic AsError(Diagnostic diagnostic) =>
        diagnostic.Severity == DiagnosticSeverity.Warning
            ? new Diagnostic(diagnostic.Code, DiagnosticSeverity.Error, diagnostic.Message)
            : diagnostic;
}
