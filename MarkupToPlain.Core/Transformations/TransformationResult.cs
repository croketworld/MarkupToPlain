using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;

namespace MarkupToPlain.Core.Transformations;

/// <summary>Represents the outcome of applying a <see cref="TransformationPipeline"/>.</summary>
public sealed class TransformationResult
{
    /// <summary>Initializes a new <see cref="TransformationResult"/>.</summary>
    public TransformationResult(Document document, IReadOnlyList<Diagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(diagnostics);
        Document = document;
        Diagnostics = diagnostics.ToArray();
    }

    /// <summary>Gets the transformed document.</summary>
    public Document Document { get; }

    /// <summary>Gets diagnostics recorded during transformations.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
}
