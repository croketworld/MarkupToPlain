using System;
using System.Collections.Generic;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Resources;

namespace MarkupToPlain.Core.Conversion;

/// <summary>Resolves compatible readers and writers for requested conversions.</summary>
public sealed class ConversionPlanner
{
    private readonly FormatRegistry _registry;

    /// <summary>Initializes a new <see cref="ConversionPlanner"/>.</summary>
    public ConversionPlanner(FormatRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
    }

    /// <summary>Builds a <see cref="ConversionPlan"/> or returns diagnostics explaining why no route exists.</summary>
    public ConversionPlan? CreatePlan(
        FormatIdentifier sourceFormat,
        FormatIdentifier targetFormat,
        out IReadOnlyList<Diagnostic> diagnostics)
    {
        var issues = new List<Diagnostic>();

        if (sourceFormat.IsEmpty)
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.FormatUnknown,
                DiagnosticSeverity.Error,
                CoreStrings.SourceFormatIdentifierEmpty));
        }

        if (targetFormat.IsEmpty)
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.FormatUnknown,
                DiagnosticSeverity.Error,
                CoreStrings.TargetFormatIdentifierEmpty));
        }

        var reader = sourceFormat.IsEmpty ? null : _registry.GetReader(sourceFormat);
        if (!sourceFormat.IsEmpty && reader is null)
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.UnsupportedConversionPath,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.NoReaderRegisteredForSource, sourceFormat)));
        }

        var writer = targetFormat.IsEmpty ? null : _registry.GetWriter(targetFormat);
        if (!targetFormat.IsEmpty && writer is null)
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.UnsupportedConversionPath,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.NoWriterRegisteredForTarget, targetFormat)));
        }

        diagnostics = issues;
        if (reader is null || writer is null || issues.Count > 0)
        {
            return null;
        }

        return new ConversionPlan(sourceFormat, targetFormat, ConversionPath.ViaIntermediateDocument, reader, writer);
    }
}
