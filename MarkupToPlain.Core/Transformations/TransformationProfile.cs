using System;
using System.Collections.Generic;
using MarkupToPlain.Core.Resources;

namespace MarkupToPlain.Core.Transformations;

/// <summary>Represents a declarative, versioned transformation profile.</summary>
public sealed class TransformationProfile
{
    private const string DefaultSchemaVersion = "1.0";
    private const string NormalizeWhitespaceOperation = "NORMALIZE-WHITESPACE";
    private const string DropBlockOperation = "DROP-BLOCK";
    private const string ReplaceTextOperation = "REPLACE-TEXT";
    private const string KindParameter = "kind";
    private const string FindParameter = "find";
    private const string ReplaceParameter = "replace";

    /// <summary>Gets or sets the schema version (currently <c>1.0</c>).</summary>
    public string SchemaVersion { get; init; } = DefaultSchemaVersion;

    /// <summary>Gets or sets the profile name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets or sets profile variables.</summary>
    public IReadOnlyDictionary<string, string> Variables { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets or sets the ordered transformation rules.</summary>
    public IReadOnlyList<TransformationRuleDefinition> Rules { get; init; } =
        Array.Empty<TransformationRuleDefinition>();

    /// <summary>Builds a <see cref="TransformationPipeline"/> from validated rules.</summary>
    public TransformationPipeline BuildPipeline()
    {
        var list = new List<ITransformation>(Rules.Count);
        for (var i = 0; i < Rules.Count; i++)
        {
            list.Add(CreateTransformation(Rules[i]));
        }

        return new TransformationPipeline(list, Variables);
    }

    private static ITransformation CreateTransformation(TransformationRuleDefinition rule)
    {
        var op = rule.Operation.Trim().ToUpperInvariant();
        return op switch
        {
            NormalizeWhitespaceOperation => BuiltInTransformations.NormalizeWhitespace(),
            DropBlockOperation => BuiltInTransformations.DropBlockKind(
                rule.Parameters.GetValueOrDefault(KindParameter) ?? throw new InvalidOperationException(CoreStrings.DropBlockRequiresKind)),
            ReplaceTextOperation => BuiltInTransformations.ReplaceText(
                rule.Parameters.GetValueOrDefault(FindParameter) ?? throw new InvalidOperationException(CoreStrings.ReplaceTextRequiresFind),
                rule.Parameters.GetValueOrDefault(ReplaceParameter) ?? string.Empty),
            _ => throw new InvalidOperationException(CoreStrings.Format(CoreStrings.UnsupportedTransformationOperation, rule.Operation))
        };
    }
}
