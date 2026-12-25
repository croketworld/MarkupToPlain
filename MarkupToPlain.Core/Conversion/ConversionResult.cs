using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Core.Conversion;

/// <summary>Represents the outcome of a document conversion operation.</summary>
public sealed class ConversionResult
{
    private ConversionResult(
        ConversionStatus status,
        string? content,
        ReadOnlyMemory<byte> binaryContent,
        Document? document,
        FormatIdentifier? sourceFormat,
        FormatIdentifier? targetFormat,
        IReadOnlyList<Diagnostic> diagnostics,
        LossReport lossReport)
    {
        Status = status;
        Content = content;
        BinaryContent = binaryContent;
        Document = document;
        SourceFormat = sourceFormat;
        TargetFormat = targetFormat;
        Diagnostics = diagnostics;
        LossReport = lossReport;
    }

    /// <summary>Gets the overall status of the conversion.</summary>
    public ConversionStatus Status { get; }

    /// <summary>Gets a value indicating whether conversion succeeded.</summary>
    public bool Succeeded => Status is ConversionStatus.Succeeded or ConversionStatus.SucceededWithWarnings;

    /// <summary>Gets the converted textual output, if applicable.</summary>
    public string? Content { get; }

    /// <summary>Gets the converted binary output, if applicable.</summary>
    public ReadOnlyMemory<byte> BinaryContent { get; }

    /// <summary>Gets the intermediate document model, when retained or produced.</summary>
    public Document? Document { get; }

    /// <summary>Gets the resolved source format identifier, if known.</summary>
    public FormatIdentifier? SourceFormat { get; }

    /// <summary>Gets the resolved target format identifier, if known.</summary>
    public FormatIdentifier? TargetFormat { get; }

    /// <summary>Gets the diagnostics emitted during conversion.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    /// <summary>Gets the structured loss report for the conversion.</summary>
    public LossReport LossReport { get; }

    /// <summary>Creates a successful conversion result.</summary>
    public static ConversionResult Success(
        string? content,
        FormatIdentifier sourceFormat,
        FormatIdentifier targetFormat,
        IReadOnlyList<Diagnostic>? diagnostics = null,
        LossReport? lossReport = null,
        Document? document = null,
        ReadOnlyMemory<byte> binaryContent = default)
    {
        var list = diagnostics ?? Array.Empty<Diagnostic>();
        var hasWarning = HasWarningOrLoss(list);
        var status = hasWarning ? ConversionStatus.SucceededWithWarnings : ConversionStatus.Succeeded;
        return new ConversionResult(
            status,
            content,
            binaryContent,
            document,
            sourceFormat,
            targetFormat,
            list,
            lossReport ?? LossReport.Empty);
    }

    /// <summary>Creates a failed conversion result.</summary>
    public static ConversionResult Failure(
        IReadOnlyList<Diagnostic> diagnostics,
        FormatIdentifier? sourceFormat = null,
        FormatIdentifier? targetFormat = null,
        LossReport? lossReport = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        return new ConversionResult(
            ConversionStatus.Failed,
            null,
            ReadOnlyMemory<byte>.Empty,
            null,
            sourceFormat,
            targetFormat,
            diagnostics,
            lossReport ?? LossReport.Empty);
    }

    /// <summary>Creates a result rejected by the configured loss policy.</summary>
    public static ConversionResult Rejected(
        IReadOnlyList<Diagnostic> diagnostics,
        LossReport lossReport,
        FormatIdentifier? sourceFormat = null,
        FormatIdentifier? targetFormat = null,
        Document? document = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(lossReport);
        return new ConversionResult(
            ConversionStatus.RejectedByPolicy,
            null,
            ReadOnlyMemory<byte>.Empty,
            document,
            sourceFormat,
            targetFormat,
            diagnostics,
            lossReport);
    }

    /// <summary>Creates a cancelled conversion result.</summary>
    public static ConversionResult Cancelled(
        IReadOnlyList<Diagnostic>? diagnostics = null,
        FormatIdentifier? sourceFormat = null,
        FormatIdentifier? targetFormat = null) =>
        new(
            ConversionStatus.Cancelled,
            null,
            ReadOnlyMemory<byte>.Empty,
            null,
            sourceFormat,
            targetFormat,
            diagnostics ?? Array.Empty<Diagnostic>(),
            LossReport.Empty);

    private static bool HasWarningOrLoss(IReadOnlyList<Diagnostic> diagnostics) =>
        diagnostics.Any(static d => d.Severity is DiagnosticSeverity.Warning or DiagnosticSeverity.InformationLoss);
}
