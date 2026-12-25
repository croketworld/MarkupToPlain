namespace MarkupToPlain.Core.Transformations;

/// <summary>Factory helpers for built-in, code-free typed IR transformations.</summary>
public static class BuiltInTransformations
{
    /// <summary>Creates a <see cref="DropBlockKindTransformation"/> for <paramref name="blockKind"/>.</summary>
    public static ITransformation DropBlockKind(string blockKind) =>
        new DropBlockKindTransformation(blockKind);

    /// <summary>Creates a <see cref="NormalizeWhitespaceTransformation"/>.</summary>
    public static ITransformation NormalizeWhitespace() =>
        new NormalizeWhitespaceTransformation();

    /// <summary>Creates a <see cref="ReplaceTextTransformation"/>.</summary>
    public static ITransformation ReplaceText(string find, string replaceWith) =>
        new ReplaceTextTransformation(find, replaceWith);
}
