namespace MarkupToPlain.CLI.IO;

internal sealed record ResolvedInput(
    string SourceIdentifier,
    string? FilePath,
    string? BaseDirectory,
    bool IsStandardInput);
