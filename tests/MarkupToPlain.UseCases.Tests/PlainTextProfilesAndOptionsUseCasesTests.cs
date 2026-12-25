using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.UseCases.Tests;

/// <summary>Covers plain-text rendering profiles and conversion option customization use cases.</summary>
public sealed class PlainTextProfilesAndOptionsUseCasesTests
{
    private readonly DocumentConversionEngine _engine = FormatCatalog.CreateDefaultEngine();

    /// <summary>Verifies accessible profile labels structural headings and renders link targets clearly.</summary>
    [Fact]
    public async Task AccessibleProfileRendersSemanticLabelsAndLinks()
    {
        const string md = "# Overview\n\nVisit [Docs](https://example.org) and ![Diagram](chart.png).";
        using var input = FormatInput.FromText(md, new FormatIdentifier("markdown"));

        var options = new ConversionOptions
        {
            TextProfile = "accessible",
            IncludeLinkTargets = true,
            IncludeImageAlternatives = true
        };

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt"), options).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Contains("Overview", result.Content, StringComparison.Ordinal);
        Assert.Contains("https://example.org", result.Content, StringComparison.Ordinal);
        Assert.Contains("Diagram", result.Content, StringComparison.Ordinal);
    }

    /// <summary>Verifies compact profile collapses excess blank lines while readable preserves paragraph spacing.</summary>
    [Fact]
    public async Task CompactProfileMinimizesBlankLinesComparedToReadable()
    {
        const string md = "# Title\n\nFirst paragraph.\n\nSecond paragraph.";

        using var readableInput = FormatInput.FromText(md, new FormatIdentifier("markdown"));
        var readable = await _engine.ConvertAsync(readableInput, new FormatIdentifier("txt"), new ConversionOptions { TextProfile = "readable" }).ConfigureAwait(true);

        using var compactInput = FormatInput.FromText(md, new FormatIdentifier("markdown"));
        var compact = await _engine.ConvertAsync(compactInput, new FormatIdentifier("txt"), new ConversionOptions { TextProfile = "compact" }).ConfigureAwait(true);

        Assert.True(readable.Succeeded);
        Assert.True(compact.Succeeded);
        Assert.DoesNotContain("\n\n", compact.Content, StringComparison.Ordinal);
        Assert.True(compact.Content!.Length <= readable.Content!.Length);
    }

    /// <summary>Verifies link targets, image alternatives, footnotes, and metadata toggles behave as configured.</summary>
    [Fact]
    public async Task OptionFlagsControlLinksImagesFootnotesAndMetadataEmission()
    {
        const string html = "<html><head><title>Report</title></head><body><p>Read <a href=\"https://a.test\">link</a> and <img src=\"a.png\" alt=\"Chart\" />.</p></body></html>";
        using var omittedInput = FormatInput.FromText(html, new FormatIdentifier("html"));

        var omitted = await _engine.ConvertAsync(omittedInput, new FormatIdentifier("txt"), new ConversionOptions
        {
            IncludeLinkTargets = false,
            IncludeImageAlternatives = false,
            IncludeMetadata = false
        }).ConfigureAwait(true);

        Assert.True(omitted.Succeeded);
        Assert.DoesNotContain("https://a.test", omitted.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Chart", omitted.Content, StringComparison.Ordinal);

        var doc = new Document(
            [new ParagraphNode([new TextRunNode("Body")])],
            new DocumentMetadata(title: "Spec", author: "Team"),
            footnotes: [new FootnoteNode("1", [new ParagraphNode([new TextRunNode("Extra note")])])]);

        var registry = FormatCatalog.CreateDefaultRegistry();
        var writer = registry.GetWriter(new FormatIdentifier("txt"))!;
        using var ms = new MemoryStream();
        using var output = new FormatOutput(ms, new FormatIdentifier("txt"), Encoding.UTF8);

        var withMeta = await writer.WriteAsync(doc, output, new ConversionOptions { IncludeMetadata = true, IncludeFootnotes = true }).ConfigureAwait(true);
        Assert.Contains("Spec", withMeta.TextContent, StringComparison.Ordinal);
        Assert.Contains("Extra note", withMeta.TextContent, StringComparison.Ordinal);
    }

    /// <summary>Verifies invalid option configurations fail validation before execution.</summary>
    [Fact]
    public async Task InvalidConversionOptionsFailValidation()
    {
        using var input = FormatInput.FromText("hello", new FormatIdentifier("markdown"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _engine.ConvertAsync(input, new FormatIdentifier("txt"), new ConversionOptions { TextProfile = "nonexistent" })).ConfigureAwait(true);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _engine.ConvertAsync(input, new FormatIdentifier("txt"), new ConversionOptions { Timeout = TimeSpan.Zero })).ConfigureAwait(true);
    }
}
