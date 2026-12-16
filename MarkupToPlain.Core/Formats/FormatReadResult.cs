using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;

namespace MarkupToPlain.Core.Formats;

/// <summary>Represents the result of reading a source stream into the intermediate document model.</summary>
public sealed class FormatReadResult
{
    /// <summary>Initializes a new <see cref="FormatReadResult"/>.</summary>
    public FormatReadResult(
        Document? document,
        IReadOnlyList<Diagnostic>? diagnostics = null,
        IReadOnlyList<LossItem>? lossItems = null)
    {
        Document = document;
        Diagnostics = diagnostics is null ? Array.Empty<Diagnostic>() : diagnostics.ToArray();
        LossItems = lossItems is null ? Array.Empty<LossItem>() : lossItems.ToArray();
    }

    /// <summary>Gets the parsed intermediate document, or <see langword="null"/> on fatal read failure.</summary>
    public Document? Document { get; }

    /// <summary>Gets diagnostics emitted while reading.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    /// <summary>Gets known information-loss items detected during reading.</summary>
    public IReadOnlyList<LossItem> LossItems { get; }

    /// <summary>Gets whether reading produced a document without error-level diagnostics.</summary>
    public bool Succeeded =>
        Document is not null && Diagnostics.All(static d => d.Severity != DiagnosticSeverity.Error);
}
