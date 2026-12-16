using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MarkupToPlain.Core.Documents;

namespace MarkupToPlain.Core.Transformations;

/// <summary>Executes an ordered sequence of typed document transformations.</summary>
public sealed class TransformationPipeline
{
    private readonly ITransformation[] _transformations;
    private readonly IReadOnlyDictionary<string, string>? _variables;

    /// <summary>Initializes a new <see cref="TransformationPipeline"/>.</summary>
    public TransformationPipeline(
        IEnumerable<ITransformation> transformations,
        IReadOnlyDictionary<string, string>? variables = null)
    {
        ArgumentNullException.ThrowIfNull(transformations);
        _transformations = transformations.ToArray();
        _variables = variables;
    }

    /// <summary>Gets the configured transformations.</summary>
    public IReadOnlyList<ITransformation> Transformations => _transformations;

    /// <summary>Applies all configured transformations sequentially.</summary>
    public TransformationResult Apply(Document document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        var context = new TransformationContext(_variables);
        var current = document;

        for (var i = 0; i < _transformations.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            current = _transformations[i].Apply(current, context, cancellationToken);
        }

        return new TransformationResult(current, context.Diagnostics);
    }
}
