using System.Threading;
using MarkupToPlain.Core.Documents;

namespace MarkupToPlain.Core.Transformations;

/// <summary>Defines a safe, deterministic transformation over an intermediate <see cref="Document"/>.</summary>
public interface ITransformation
{
    /// <summary>Gets the logical transformation name.</summary>
    string Name { get; }

    /// <summary>Transforms <paramref name="document"/> and returns the resulting document.</summary>
    Document Apply(Document document, TransformationContext context, CancellationToken cancellationToken = default);
}
