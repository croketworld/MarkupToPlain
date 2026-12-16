using System;
using System.Collections.Generic;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;

namespace MarkupToPlain.Core.Transformations;

/// <summary>Provides context and diagnostics collection during document transformation.</summary>
public sealed class TransformationContext
{
    private readonly List<Diagnostic> _diagnostics = new();

    /// <summary>Initializes a new <see cref="TransformationContext"/>.</summary>
    public TransformationContext(IReadOnlyDictionary<string, string>? variables = null)
    {
        Variables = variables ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Gets read-only profile variables available to transformations.</summary>
    public IReadOnlyDictionary<string, string> Variables { get; }

    /// <summary>Gets diagnostics recorded during pipeline execution.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics;

    /// <summary>Records a transformation diagnostic.</summary>
    public void AddDiagnostic(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        _diagnostics.Add(diagnostic);
    }
}
