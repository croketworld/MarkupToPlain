using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.Formats.Tests;

/// <summary>Integration tests for text-based markup, document, and subtitle format readers.</summary>
public sealed class TextFormatsTests
{
    private readonly DocumentConversionEngine _engine = FormatCatalog.CreateDefaultEngine();

    /// <summary>Verifies HTML reader strips scripts and hidden elements while extracting semantic content.</summary>
    [Fact]
    public async Task HtmlIgnoresScriptsAndExtractsSemanticContent()
    {
        const string html = "<html><head><title>Doc</title></head><body><h1>Hello</h1><script>alert(1)</script><p hidden>Secret</p><p>Visible <strong>world</strong></p></body></html>";
        using var input = FormatInput.FromText(html, new FormatIdentifier("html"), "test.html");

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.DoesNotContain("alert", result.Content, System.StringComparison.Ordinal);
        Assert.DoesNotContain("Secret", result.Content, System.StringComparison.Ordinal);
        Assert.Contains("Hello", result.Content, System.StringComparison.Ordinal);
        Assert.Contains("Visible world", result.Content, System.StringComparison.Ordinal);
        Assert.Contains(result.Diagnostics, static d => d.Code == DiagnosticCodes.ActiveContentIgnored);
    }

    /// <summary>Verifies XML validator rejects DTD and external entity declarations.</summary>
    [Fact]
    public async Task XmlBlocksDtdEntitiesSafely()
    {
        const string dtdXml = "<?xml version=\"1.0\"?><!DOCTYPE root [ <!ENTITY xxe SYSTEM \"file:///etc/passwd\"> ]><root>&xxe;</root>";
        using var input = FormatInput.FromText(dtdXml, new FormatIdentifier("xml"), "xxe.xml");

        var diagnostics = await _engine.ValidateAsync(input).ConfigureAwait(true);

        Assert.Contains(diagnostics, static d => d.Code == DiagnosticCodes.DtdBlocked && d.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>Verifies Markdown reader supports GFM tables, task lists, and footnotes.</summary>
    [Fact]
    public async Task MarkdownSupportsGfmTablesTaskListsAndFootnotes()
    {
        const string md = "# Title\n\n- [x] Done item\n- [ ] Pending item\n\n| Key | Value |\n| --- | --- |\n| A | 1 |\n\nFootnote ref[^1]\n\n[^1]: Note text";
        using var input = FormatInput.FromText(md, new FormatIdentifier("markdown"), "doc.md");

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Contains("Title", result.Content, System.StringComparison.Ordinal);
        Assert.Contains("[x] Done item", result.Content, System.StringComparison.Ordinal);
        Assert.Contains("[1] Note text", result.Content, System.StringComparison.Ordinal);

        using var again = FormatInput.FromText(md, new FormatIdentifier("markdown"), "doc.md");
        var roundTrip = await _engine.ConvertAsync(again, new FormatIdentifier("markdown")).ConfigureAwait(true);
        Assert.Contains("Footnote ref[^1]", roundTrip.Content, System.StringComparison.Ordinal);
        Assert.Contains("[^1]: Note text", roundTrip.Content, System.StringComparison.Ordinal);
    }

    /// <summary>Verifies RTF reader decodes escaped Unicode characters and skips font-table destinations.</summary>
    [Fact]
    public async Task RtfDecodesUnicodeAndSkipsDestinations()
    {
        const string rtf = @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}Hello \u241?ana\par Second line}";
        using var input = FormatInput.FromText(rtf, new FormatIdentifier("rtf"), "doc.rtf");

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.DoesNotContain("Arial", result.Content, System.StringComparison.Ordinal);
        Assert.Contains("Hello ñana", result.Content, System.StringComparison.Ordinal);
        Assert.Contains("Second line", result.Content, System.StringComparison.Ordinal);
    }

    /// <summary>Verifies AsciiDoc and reStructuredText readers ignore external include directives safely.</summary>
    [Fact]
    public async Task AsciiDocAndReStructuredTextIgnoreExternalIncludes()
    {
        const string adoc = "= Guide\n\ninclude::secret.adoc[]\n\n* First item\n";
        using var adocInput = FormatInput.FromText(adoc, new FormatIdentifier("asciidoc"), "guide.adoc");
        var adocResult = await _engine.ConvertAsync(adocInput, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(adocResult.Succeeded);
        Assert.Contains(adocResult.Diagnostics, static d => d.Code == DiagnosticCodes.ActiveContentIgnored);
        Assert.Contains("First item", adocResult.Content, System.StringComparison.Ordinal);

        const string rst = "Heading\n=======\n\n.. include:: /etc/passwd\n\nParagraph with ``code``.";
        using var rstInput = FormatInput.FromText(rst, new FormatIdentifier("rst"), "doc.rst");
        var rstResult = await _engine.ConvertAsync(rstInput, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(rstResult.Succeeded);
        Assert.Contains(rstResult.Diagnostics, static d => d.Code == DiagnosticCodes.ActiveContentIgnored);
        Assert.Contains("Paragraph with code.", rstResult.Content, System.StringComparison.Ordinal);
    }

    /// <summary>Verifies subset text, markup, XML vocabulary, and subtitle formats extract expected content.</summary>
    [Theory]
    [InlineData("org", "#+TITLE: Plan\n* Section\n- [X] Task", "Task")]
    [InlineData("textile", "h1. Heading\n\n* Bullet", "Heading")]
    [InlineData("mediawiki", "== Topic ==\n\nSome '''bold''' text.", "Some bold text.")]
    [InlineData("bbcode", "[b]Bold[/b] and [url=https://example.com]Site[/url]", "https://example.com")]
    [InlineData("latex", "\\section{Intro}\n\\input{secret.tex}\nHello \\textbf{World}.", "Hello World.")]
    [InlineData("typst", "= Title\n#import \"mod.typ\": *\nHello _Typst_.", "Hello Typst.")]
    [InlineData("mdx", "import Chart from './Chart'\n\n# Heading\n\nBody text.", "Body text.")]
    [InlineData("srt", "1\n00:00:01,000 --> 00:00:03,000\nHello <i>subtitle</i>", "00:00:01,000 --> 00:00:03,000")]
    [InlineData("webvtt", "WEBVTT\n\n00:01.000 --> 00:04.000\nCaption text", "Caption text")]
    [InlineData("svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"><title>Diagram</title><text>Label</text></svg>", "Diagram")]
    [InlineData("docbook", "<article><title>Manual</title><para>Step one.</para></article>", "Step one.")]
    public async Task SubsetFormatsExtractExpectedContentSafely(string formatId, string content, string expectedFragment)
    {
        using var input = FormatInput.FromText(content, new FormatIdentifier(formatId));
        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Contains(expectedFragment, result.Content, System.StringComparison.Ordinal);
    }
}
