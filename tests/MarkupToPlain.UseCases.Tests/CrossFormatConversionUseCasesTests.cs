using System;
using System.IO;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.UseCases.Tests;

/// <summary>Covers end-to-end cross-format document and structured-data conversion use cases.</summary>
public sealed class CrossFormatConversionUseCasesTests
{
    private readonly DocumentConversionEngine _engine = FormatCatalog.CreateDefaultEngine();

    /// <summary>Verifies bidirectional HTML and Markdown conversion preserves headings and emphasis.</summary>
    [Fact]
    public async Task ConvertsHtmlToMarkdownAndBackToHtml()
    {
        const string html = "<h1>Architecture</h1><p>Uses <strong>clean</strong> IR.</p>";
        using var htmlInput = FormatInput.FromText(html, new FormatIdentifier("html"), "arch.html");

        var toMd = await _engine.ConvertAsync(htmlInput, new FormatIdentifier("markdown")).ConfigureAwait(true);
        Assert.True(toMd.Succeeded);
        Assert.Contains("# Architecture", toMd.Content, StringComparison.Ordinal);
        Assert.Contains("**clean**", toMd.Content, StringComparison.Ordinal);

        using var mdInput = FormatInput.FromText(toMd.Content!, new FormatIdentifier("markdown"), "arch.md");
        var backToHtml = await _engine.ConvertAsync(mdInput, new FormatIdentifier("html")).ConfigureAwait(true);
        Assert.True(backToHtml.Succeeded);
        Assert.Contains("<h1>", backToHtml.Content, StringComparison.Ordinal);
        Assert.Contains("<strong>clean</strong>", backToHtml.Content, StringComparison.Ordinal);
    }

    /// <summary>Verifies Markdown compiles into an ODT package and extracts cleanly back to plain text.</summary>
    [Fact]
    public async Task ConvertsMarkdownToOdtPackageAndBackToPlainText()
    {
        const string markdown = "# Sprint Review\n\nAll tasks completed.\n\n- Alpha\n- Beta";
        using var mdInput = FormatInput.FromText(markdown, new FormatIdentifier("markdown"), "sprint.md");

        var toOdt = await _engine.ConvertAsync(mdInput, new FormatIdentifier("odt")).ConfigureAwait(true);
        Assert.True(toOdt.Succeeded);
        Assert.True(toOdt.BinaryContent.Length > 0);

        using var odtStream = new MemoryStream(toOdt.BinaryContent.ToArray(), writable: false);
        using var odtInput = new FormatInput(odtStream, "sprint.odt");
        var toTxt = await _engine.ConvertAsync(odtInput, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(toTxt.Succeeded);
        Assert.Contains("Sprint Review", toTxt.Content, StringComparison.Ordinal);
        Assert.Contains("All tasks completed.", toTxt.Content, StringComparison.Ordinal);
    }

    /// <summary>Verifies structured JSON, YAML, TOML, JSON Lines, and CSV/TSV cross-conversions preserve fields.</summary>
    [Fact]
    public async Task CrossConvertsJsonYamlTomlJsonLinesAndCsv()
    {
        const string json = "{\"project\":\"MarkupToPlain\",\"version\":11}";
        using var jsonInput = FormatInput.FromText(json, new FormatIdentifier("json"));
        var toYaml = await _engine.ConvertAsync(jsonInput, new FormatIdentifier("yaml")).ConfigureAwait(true);
        Assert.True(toYaml.Succeeded);
        Assert.Contains("project: MarkupToPlain", toYaml.Content, StringComparison.Ordinal);

        using var yamlInput = FormatInput.FromText(toYaml.Content!, new FormatIdentifier("yaml"));
        var toToml = await _engine.ConvertAsync(yamlInput, new FormatIdentifier("toml")).ConfigureAwait(true);
        Assert.True(toToml.Succeeded);
        Assert.Contains("MarkupToPlain", toToml.Content, StringComparison.Ordinal);

        const string jsonl = "{\"id\":1}\n{\"id\":2}\n";
        using var jsonlInput = FormatInput.FromText(jsonl, new FormatIdentifier("jsonl"));
        var jsonlToJson = await _engine.ConvertAsync(jsonlInput, new FormatIdentifier("json")).ConfigureAwait(true);
        Assert.True(jsonlToJson.Succeeded);
        Assert.Contains("\"id\": 2", jsonlToJson.Content, StringComparison.Ordinal);
    }

    /// <summary>Verifies CSV exports cleanly to TSV, Markdown table, and JSON.</summary>
    [Fact]
    public async Task ConvertsCsvToTsvMarkdownAndJson()
    {
        const string csv = "Name,Role\nAda,Engineer\nGrace,Admiral\n";

        using var forTsv = FormatInput.FromText(csv, new FormatIdentifier("csv"));
        var tsvResult = await _engine.ConvertAsync(forTsv, new FormatIdentifier("tsv")).ConfigureAwait(true);
        Assert.True(tsvResult.Succeeded);
        Assert.Contains("Ada\tEngineer", tsvResult.Content, StringComparison.Ordinal);

        using var forMd = FormatInput.FromText(csv, new FormatIdentifier("csv"));
        var mdResult = await _engine.ConvertAsync(forMd, new FormatIdentifier("markdown")).ConfigureAwait(true);
        Assert.True(mdResult.Succeeded);
        Assert.Contains("| Ada | Engineer |", mdResult.Content, StringComparison.Ordinal);

        using var forJson = FormatInput.FromText(csv, new FormatIdentifier("csv"));
        var jsonResult = await _engine.ConvertAsync(forJson, new FormatIdentifier("json")).ConfigureAwait(true);
        Assert.True(jsonResult.Succeeded);
        Assert.Contains("Admiral", jsonResult.Content, StringComparison.Ordinal);
    }

    /// <summary>Verifies INI, Java .properties, and XML vocabularies convert accurately.</summary>
    [Theory]
    [InlineData("ini", "[auth]\nmode = pkce\n", "json", "pkce")]
    [InlineData("properties", "cli.lang=es-ES\n", "json", "es-ES")]
    [InlineData("jsonc", "{\n// comment\n\"active\": true,\n}", "txt", "active")]
    [InlineData("opml", "<opml version=\"2.0\"><head><title>Feeds</title></head><body><outline text=\"News\"/></body></opml>", "txt", "News")]
    [InlineData("docbook", "<article><title>Handbook</title><para>Install tool.</para></article>", "txt", "Install tool.")]
    [InlineData("jats", "<article><front><article-meta><title-group><article-title>Study</article-title></title-group></article-meta></front><body><p>Findings.</p></body></article>", "txt", "Findings.")]
    public async Task ConvertsConfigJsoncAndXmlVocabularies(
        string sourceFormat,
        string payload,
        string targetFormat,
        string expectedFragment)
    {
        using var input = FormatInput.FromText(payload, new FormatIdentifier(sourceFormat));

        var result = await _engine.ConvertAsync(input, new FormatIdentifier(targetFormat)).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Contains(expectedFragment, result.Content, StringComparison.Ordinal);
    }

    /// <summary>Verifies all supported document markup and subtitle formats convert to plain text.</summary>
    [Theory]
    [InlineData("asciidoc", "= Guide\n\nParagraph *bold*.", "Paragraph bold.")]
    [InlineData("rst", "Title\n=====\n\nBody text.", "Body text.")]
    [InlineData("org", "* Heading\nSome /italic/ words.", "Some italic words.")]
    [InlineData("textile", "h1. Heading\n\nParagraph text.", "Paragraph text.")]
    [InlineData("mediawiki", "== Topic ==\n\nPlain ''item''.", "Plain item.")]
    [InlineData("bbcode", "[quote]Quoted note[/quote]", "Quoted note")]
    [InlineData("latex", "\\section{Intro}\nMain sentence.", "Main sentence.")]
    [InlineData("typst", "= Header\nTypst content.", "Typst content.")]
    [InlineData("mdx", "import A from 'a'\n\nMDX content.", "MDX content.")]
    [InlineData("srt", "1\n00:00:01,000 --> 00:00:02,000\nLine one", "Line one")]
    [InlineData("webvtt", "WEBVTT\n\n00:01.000 --> 00:02.000\nLine two", "Line two")]
    public async Task ConvertsDocumentMarkupAndSubtitleFormatsToPlainText(
        string sourceFormat,
        string content,
        string expectedFragment)
    {
        using var input = FormatInput.FromText(content, new FormatIdentifier(sourceFormat));

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Contains(expectedFragment, result.Content, StringComparison.Ordinal);
    }
}
