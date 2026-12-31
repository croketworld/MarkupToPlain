using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Resources;
using MarkupToPlain.Core.Transformations;

namespace MarkupToPlain.Core.Conversion;

/// <summary>Orchestrates format detection, reading, transformations, loss enforcement, and writing.</summary>
public sealed class DocumentConversionEngine
{
    private readonly FormatRegistry _registry;
    private readonly IFormatDetector _detector;
    private readonly ConversionPlanner _planner;

    /// <summary>Initializes a new <see cref="DocumentConversionEngine"/>.</summary>
    public DocumentConversionEngine(FormatRegistry registry, IFormatDetector? detector = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
        _detector = detector ?? new FormatDetector(registry);
        _planner = new ConversionPlanner(registry);
    }

    /// <summary>Gets the underlying format registry.</summary>
    public FormatRegistry Registry => _registry;

    /// <summary>Detects the format of <paramref name="input"/>.</summary>
    public Task<FormatDetectionResult> DetectAsync(
        FormatInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return _detector.DetectAsync(input, cancellationToken);
    }

    /// <summary>Validates <paramref name="input"/> using the registered validator or reader.</summary>
    public async Task<IReadOnlyList<Diagnostic>> ValidateAsync(
        FormatInput input,
        ConversionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var effectiveOptions = options ?? new ConversionOptions();
        effectiveOptions.Validate();

        var detection = await _detector.DetectAsync(input, cancellationToken).ConfigureAwait(false);
        var diagnostics = new List<Diagnostic>(detection.Diagnostics);
        if (detection.DetectedFormat is not FormatIdentifier formatId)
        {
            return diagnostics;
        }

        var validator = _registry.GetValidator(formatId);
        if (validator is not null)
        {
            var validationIssues = await validator.ValidateAsync(input, effectiveOptions, cancellationToken).ConfigureAwait(false);
            diagnostics.AddRange(validationIssues);
            return diagnostics;
        }

        var reader = _registry.GetReader(formatId);
        if (reader is null)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.UnsupportedConversionPath,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.NoValidatorOrReaderRegistered, formatId)));
            return diagnostics;
        }

        var readResult = await reader.ReadAsync(input, effectiveOptions, cancellationToken).ConfigureAwait(false);
        diagnostics.AddRange(readResult.Diagnostics);
        if (readResult.Document is not null)
        {
            diagnostics.AddRange(readResult.Document.ValidateLimits(effectiveOptions));
        }

        return diagnostics;
    }

    /// <summary>Converts a stream into <paramref name="targetFormat"/>.</summary>
    public async Task<ConversionResult> ConvertAsync(
        Stream inputStream,
        string sourceFormat,
        string targetFormat,
        ConversionOptions? options = null,
        TransformationPipeline? transformations = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetFormat);

        FormatIdentifier? declaredSource = string.IsNullOrWhiteSpace(sourceFormat)
            ? null
            : new FormatIdentifier(sourceFormat);

        using var input = new FormatInput(inputStream, declaredFormat: declaredSource, leaveOpen: true);
        return await ConvertAsync(input, new FormatIdentifier(targetFormat), options, transformations, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Converts <paramref name="input"/> into <paramref name="targetFormat"/>.</summary>
    public async Task<ConversionResult> ConvertAsync(
        FormatInput input,
        FormatIdentifier targetFormat,
        ConversionOptions? options = null,
        TransformationPipeline? transformations = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var effectiveOptions = options ?? new ConversionOptions();
        effectiveOptions.Validate();

        using var timeoutCts = new CancellationTokenSource(effectiveOptions.Timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        return await ExecuteConversionAsync(
            input,
            targetFormat,
            effectiveOptions,
            transformations,
            linkedCts.Token).ConfigureAwait(false);
    }

    private async Task<ConversionResult> ExecuteConversionAsync(
        FormatInput input,
        FormatIdentifier targetFormat,
        ConversionOptions options,
        TransformationPipeline? transformations,
        CancellationToken cancellationToken)
    {
        var diagnostics = new List<Diagnostic>();
        var detection = await TryDetectAsync(input, diagnostics, cancellationToken).ConfigureAwait(false);
        if (detection is null)
        {
            return cancellationToken.IsCancellationRequested
                ? ConversionResult.Cancelled(diagnostics, targetFormat: targetFormat)
                : ConversionResult.Failure(diagnostics, targetFormat: targetFormat);
        }

        diagnostics.AddRange(detection.Diagnostics);
        if (detection.DetectedFormat is not FormatIdentifier sourceFormat)
        {
            return ConversionResult.Failure(diagnostics, targetFormat: targetFormat);
        }

        var plan = _planner.CreatePlan(sourceFormat, targetFormat, out var planDiagnostics);
        diagnostics.AddRange(planDiagnostics);
        if (plan is null)
        {
            return ConversionResult.Failure(diagnostics, sourceFormat, targetFormat);
        }

        if (input.Stream.CanSeek && input.Stream.Length > options.MaxInputBytes)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InputTooLarge,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.InputStreamExceedsMaxBytes, input.Stream.Length, options.MaxInputBytes)));
            return ConversionResult.Failure(diagnostics, sourceFormat, targetFormat);
        }

        var readResult = await TryReadAsync(plan.Reader, input, options, diagnostics, cancellationToken).ConfigureAwait(false);
        if (readResult is null || !readResult.Succeeded || readResult.Document is null)
        {
            AppendDiagnosticsIfPresent(readResult?.Diagnostics, diagnostics);
            return CreateFailureOrCancelled(diagnostics, sourceFormat, targetFormat, cancellationToken);
        }

        diagnostics.AddRange(readResult.Diagnostics);
        var document = readResult.Document;

        var limitIssues = document.ValidateLimits(options);
        if (limitIssues.Count > 0)
        {
            diagnostics.AddRange(limitIssues);
            return ConversionResult.Failure(diagnostics, sourceFormat, targetFormat);
        }

        var (transformedDocument, transformFailed) = ApplyTransformations(transformations, document, diagnostics, cancellationToken);
        if (transformFailed)
        {
            return ConversionResult.Failure(diagnostics, sourceFormat, targetFormat);
        }

        document = transformedDocument;
        var combinedLosses = new List<LossItem>(readResult.LossItems);
        var estimatedWriteLoss = plan.Writer.EstimateLoss(document, options);
        combinedLosses.AddRange(estimatedWriteLoss.Items);

        if (combinedLosses.Count > 0 && options.LossPolicy == LossPolicy.Fail)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InformationLossRejected,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.InformationLossRejectedMessage, sourceFormat, targetFormat, combinedLosses.Count)));
            return ConversionResult.Rejected(diagnostics, new LossReport(combinedLosses), sourceFormat, targetFormat, document);
        }

        using var outputStream = new MemoryStream();
        using var output = new FormatOutput(outputStream, targetFormat, options.DefaultEncoding, leaveOpen: true);
        var writeResult = await TryWriteAsync(plan.Writer, document, output, options, diagnostics, cancellationToken).ConfigureAwait(false);
        if (writeResult is null || !writeResult.Succeeded)
        {
            AppendDiagnosticsIfPresent(writeResult?.Diagnostics, diagnostics);
            return CreateFailureOrCancelled(diagnostics, sourceFormat, targetFormat, cancellationToken);
        }

        diagnostics.AddRange(writeResult.Diagnostics);
        MergeDistinctLosses(combinedLosses, writeResult.LossItems);

        var finalLossReport = combinedLosses.Count == 0 ? LossReport.Empty : new LossReport(combinedLosses);
        if (finalLossReport.HasLoss && options.LossPolicy == LossPolicy.Warn)
        {
            EmitLossWarnings(finalLossReport, diagnostics);
        }

        var binary = outputStream.ToArray();
        var textContent = writeResult.TextContent ?? options.DefaultEncoding.GetString(binary);

        return ConversionResult.Success(
            textContent,
            sourceFormat,
            targetFormat,
            diagnostics,
            finalLossReport,
            document,
            binary);
    }

    private static void AppendDiagnosticsIfPresent(IReadOnlyList<Diagnostic>? extra, List<Diagnostic> target)
    {
        if (extra is not null)
        {
            target.AddRange(extra);
        }
    }

    private static ConversionResult CreateFailureOrCancelled(
        List<Diagnostic> diagnostics,
        FormatIdentifier sourceFormat,
        FormatIdentifier targetFormat,
        CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? ConversionResult.Cancelled(diagnostics, sourceFormat, targetFormat)
            : ConversionResult.Failure(diagnostics, sourceFormat, targetFormat);

    private static (Document Document, bool Failed) ApplyTransformations(
        TransformationPipeline? transformations,
        Document document,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (transformations is null)
        {
            return (document, false);
        }

        var transformResult = transformations.Apply(document, cancellationToken);
        diagnostics.AddRange(transformResult.Diagnostics);
        return (transformResult.Document, HasFatalError(transformResult.Diagnostics));
    }

    private static void MergeDistinctLosses(List<LossItem> combinedLosses, IReadOnlyList<LossItem> candidates)
    {
        for (var i = 0; i < candidates.Count; i++)
        {
            AddIfMissing(combinedLosses, candidates[i]);
        }
    }

    private static void AddIfMissing(List<LossItem> combinedLosses, LossItem item)
    {
        if (!ContainsLoss(combinedLosses, item))
        {
            combinedLosses.Add(item);
        }
    }

    private async Task<FormatDetectionResult?> TryDetectAsync(
        FormatInput input,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _detector.DetectAsync(input, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.OperationCancelledOrTimedOut,
                DiagnosticSeverity.Error,
                CoreStrings.FormatDetectionTimedOut));
            return null;
        }
    }

    private static async Task<FormatReadResult?> TryReadAsync(
        IFormatReader reader,
        FormatInput input,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        try
        {
            return await reader.ReadAsync(input, options, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.OperationCancelledOrTimedOut,
                DiagnosticSeverity.Error,
                CoreStrings.DocumentReadTimedOut));
            return null;
        }
        catch (InvalidOperationException ex)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InputTooLarge,
                DiagnosticSeverity.Error,
                ex.Message));
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A damaged file makes the libraries that read it fail in many ways, and none may stop the other documents.
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InvalidSyntax,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.DocumentDamaged, ex.Message)));
            return null;
        }
    }

    private static async Task<FormatWriteResult?> TryWriteAsync(
        IFormatWriter writer,
        Document document,
        FormatOutput output,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        try
        {
            return await writer.WriteAsync(document, output, options, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.OperationCancelledOrTimedOut,
                DiagnosticSeverity.Error,
                CoreStrings.DocumentWriteTimedOut));
            return null;
        }
    }

    private static void EmitLossWarnings(LossReport lossReport, List<Diagnostic> diagnostics)
    {
        for (var i = 0; i < lossReport.Items.Count; i++)
        {
            var item = lossReport.Items[i];
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InformationLossDetected,
                DiagnosticSeverity.InformationLoss,
                CoreStrings.Format(CoreStrings.LossWarningMessage, item.Feature, item.Reason, item.Occurrences)));
        }
    }

    private static bool ContainsLoss(List<LossItem> list, LossItem candidate) =>
        list.Any(item =>
            string.Equals(item.Feature, candidate.Feature, StringComparison.Ordinal) &&
            string.Equals(item.Reason, candidate.Reason, StringComparison.Ordinal));

    private static bool HasFatalError(IReadOnlyList<Diagnostic> diagnostics) =>
        diagnostics.Any(static d => d.Severity == DiagnosticSeverity.Error);
}
