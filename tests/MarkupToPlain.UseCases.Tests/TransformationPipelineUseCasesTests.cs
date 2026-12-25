using System;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Transformations;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.UseCases.Tests;

/// <summary>Covers declarative transformation profile validation and conversion pipeline use cases.</summary>
public sealed class TransformationPipelineUseCasesTests
{
    private readonly DocumentConversionEngine _engine = FormatCatalog.CreateDefaultEngine();

    /// <summary>Verifies a valid JSON transformation profile builds a pipeline and transforms IR before writing.</summary>
    [Fact]
    public async Task DeclarativeProfileFiltersBlocksReplacesTextAndNormalizesWhitespace()
    {
        const string profileJson = """
            {
              "schemaVersion": "1.0",
              "name": "sanitize-for-rag",
              "variables": { "tenant": "acme" },
              "rules": [
                { "operation": "drop-block", "parameters": { "kind": "CodeBlock" } },
                { "operation": "replace-text", "parameters": { "find": "DRAFT", "replace": "FINAL" } },
                { "operation": "normalize-whitespace" }
              ]
            }
            """;

        var profile = TransformationProfileValidator.TryParseJson(profileJson, out var diagnostics);
        Assert.NotNull(profile);
        Assert.Empty(diagnostics);

        var pipeline = profile.BuildPipeline();
        const string markdown = "# DRAFT Specification\n\nKeep   this    paragraph.\n\n```bash\nrm -rf /tmp/secret\n```";
        using var input = FormatInput.FromText(markdown, new FormatIdentifier("markdown"));

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt"), new ConversionOptions(), pipeline).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Contains("FINAL Specification", result.Content, StringComparison.Ordinal);
        Assert.Contains("Keep this paragraph.", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("rm -rf", result.Content, StringComparison.Ordinal);
    }

    /// <summary>Verifies invalid schema versions, missing parameters, and malformed JSON fail profile validation cleanly.</summary>
    [Theory]
    [InlineData("{ not-valid-json")]
    [InlineData("[]")]
    [InlineData("{\"schemaVersion\":\"2.0\",\"rules\":[]}")]
    [InlineData("{\"schemaVersion\":\"1.0\",\"rules\":[{\"operation\":\"unknown-op\"}]}")]
    [InlineData("{\"schemaVersion\":\"1.0\",\"rules\":[{\"operation\":\"drop-block\",\"parameters\":{}}]}")]
    [InlineData("{\"schemaVersion\":\"1.0\",\"rules\":[{\"operation\":\"replace-text\",\"parameters\":{\"replace\":\"x\"}}]}")]
    public static void InvalidProfilesReportTransformationErrorDiagnostics(string json)
    {
        var profile = TransformationProfileValidator.TryParseJson(json, out var diagnostics);

        Assert.Null(profile);
        Assert.Contains(diagnostics, static d => d.Code == DiagnosticCodes.TransformationError && d.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>Verifies built-in transformations can be composed programmatically via BuiltInTransformations.</summary>
    [Fact]
    public async Task ProgrammaticPipelineDropsTablesAndReplacesTokens()
    {
        var pipeline = new TransformationPipeline([
            BuiltInTransformations.DropBlockKind("Table"),
            BuiltInTransformations.ReplaceText("OldBrand", "NewBrand")
        ]);

        const string html = "<p>Welcome to OldBrand.</p><table><tr><td>DroppedCell</td></tr></table>";
        using var input = FormatInput.FromText(html, new FormatIdentifier("html"));

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt"), new ConversionOptions(), pipeline).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Contains("Welcome to NewBrand.", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("DroppedCell", result.Content, StringComparison.Ordinal);
    }
}
