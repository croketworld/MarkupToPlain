using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Compatibility;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Text;
using MarkupToPlain.Core.Transformations;
using Xunit;

namespace MarkupToPlain.Core.Tests.Conversion;

/// <summary>Integration tests for <see cref="DocumentConversionEngine"/>, transformations, and legacy compatibility.</summary>
public sealed class DocumentConversionEngineTests
{
    /// <summary>Verifies loss policy enforcement and transformation execution end-to-end.</summary>
    [Fact]
    public static async Task EngineEnforcesLossPolicyAndAppliesTransformationsAsync()
    {
        var registry = new FormatRegistry();
        registry.RegisterReader(new StubReader());
        registry.RegisterWriter(new PlainTextWriter());

        var engine = new DocumentConversionEngine(registry);

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("sample"));
        var rejected = await engine.ConvertAsync(
            stream,
            "stub",
            "txt",
            new ConversionOptions { LossPolicy = LossPolicy.Fail }).ConfigureAwait(true);

        Assert.False(rejected.Succeeded);
        Assert.Equal(ConversionStatus.RejectedByPolicy, rejected.Status);

        stream.Position = 0;
        var profile = TransformationProfileValidator.TryParseJson(
            """
            {
              "schemaVersion": "1.0",
              "name": "strip-and-replace",
              "rules": [
                { "operation": "replace-text", "parameters": { "find": "world", "replace": "planet" } }
              ]
            }
            """,
            out var profileIssues);

        Assert.NotNull(profile);
        Assert.Empty(profileIssues);

        var allowed = await engine.ConvertAsync(
            stream,
            "stub",
            "txt",
            new ConversionOptions { LossPolicy = LossPolicy.Warn },
            profile.BuildPipeline()).ConfigureAwait(true);

        Assert.True(allowed.Succeeded);
        Assert.Equal(ConversionStatus.SucceededWithWarnings, allowed.Status);
        Assert.Contains("Hello planet", allowed.Content, StringComparison.Ordinal);

        var legacy = new LegacyTextCleanerAdapter(engine);
        Assert.Contains("Hello world", legacy.Clean("sample", ".stub"), StringComparison.Ordinal);
    }
}
