using System;
using MarkupToPlain.Core;
using MarkupToPlain.Core.Compatibility;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.UseCases.Tests;

/// <summary>Covers legacy and adapter plain-text cleaning use cases across supported extensions.</summary>
public sealed class TextCleaningUseCasesTests
{
    private readonly MarkupTextCleaner _cleaner = new();
    private readonly LegacyTextCleanerAdapter _adapter = new(FormatCatalog.CreateDefaultEngine());

    /// <summary>Verifies HTML scripts, styles, and entities are cleaned cleanly.</summary>
    [Fact]
    public void CleansHtmlContentRemovingScriptsAndDecodingEntities()
    {
        const string html = "<html><head><style>body{color:red}</style></head><body><h1>Notice</h1><script>alert('x')</script><p>AT&amp;T &amp; Co</p></body></html>";

        var cleaned = _cleaner.Clean(html, ".html");

        Assert.DoesNotContain("alert", cleaned, StringComparison.Ordinal);
        Assert.DoesNotContain("color:red", cleaned, StringComparison.Ordinal);
        Assert.Contains("Notice", cleaned, StringComparison.Ordinal);
        Assert.Contains("AT&T & Co", cleaned, StringComparison.Ordinal);
    }

    /// <summary>Verifies XML and SVG payloads extract text nodes while stripping markup.</summary>
    [Theory]
    [InlineData(".xml", "<catalog><book><title>Clean Code</title></book></catalog>", "Clean Code")]
    [InlineData(".svg", "<svg><title>Chart</title><text>Revenue</text></svg>", "Revenue")]
    public void CleansXmlAndSvgPayloads(string extension, string payload, string expected)
    {
        var cleaned = _cleaner.Clean(payload, extension);

        Assert.Contains(expected, cleaned, StringComparison.Ordinal);
        Assert.DoesNotContain("<", cleaned, StringComparison.Ordinal);
    }

    /// <summary>Verifies Markdown links, images, headings, and fences are normalized to plain text.</summary>
    [Fact]
    public void CleansMarkdownFormattingAndLinks()
    {
        const string md = "# Release Notes\n\nSee [Guide](https://example.com) and ![Logo](logo.png) with **bold**.\n\n```csharp\nvar x = 1;\n```";

        var cleaned = _cleaner.Clean(md, ".md");

        Assert.Contains("Release Notes", cleaned, StringComparison.Ordinal);
        Assert.Contains("See Guide and Logo with bold.", cleaned, StringComparison.Ordinal);
        Assert.Contains("var x = 1;", cleaned, StringComparison.Ordinal);
        Assert.DoesNotContain("```", cleaned, StringComparison.Ordinal);
    }

    /// <summary>Verifies JSON, YAML, CSV, and TSV payloads normalize into readable text.</summary>
    [Theory]
    [InlineData(".json", "{\"service\":\"api\",\"port\":8080}", "api")]
    [InlineData(".yaml", "- name: worker\n- enabled: true", "name: worker")]
    [InlineData(".csv", "col1,col2\nval1,val2", "val1 val2")]
    [InlineData(".tsv", "col1\tcol2\nval1\tval2", "val1 val2")]
    public void CleansStructuredFormatsConsistently(string extension, string payload, string expected)
    {
        var cleaned = _cleaner.Clean(payload, extension);

        Assert.Contains(expected, cleaned, StringComparison.Ordinal);
    }

    /// <summary>Verifies unknown extensions pass content through unchanged and null arguments throw.</summary>
    [Fact]
    public void UnknownExtensionReturnsOriginalAndNullThrows()
    {
        const string text = "Raw unformatted note";

        Assert.Equal(text, _cleaner.Clean(text, ".unknown"));
        Assert.Throws<ArgumentNullException>(() => _cleaner.Clean(null!, ".txt"));
        Assert.Throws<ArgumentNullException>(() => _cleaner.Clean(text, null!));
    }

    /// <summary>Verifies the legacy compatibility adapter delegates registered extensions through the modern conversion engine.</summary>
    [Fact]
    public void LegacyAdapterRoutesSupportedExtensionThroughConversionEngine()
    {
        const string html = "<h1>Header</h1><p>Paragraph <em>emphasis</em>.</p>";

        var result = _adapter.Clean(html, ".html");

        Assert.Contains("Header", result, StringComparison.Ordinal);
        Assert.Contains("Paragraph emphasis.", result, StringComparison.Ordinal);
    }

    /// <summary>Verifies the legacy adapter falls back safely when extension is unknown.</summary>
    [Fact]
    public void LegacyAdapterFallsBackForUnregisteredExtension()
    {
        const string raw = "Custom plain body";

        var result = _adapter.Clean(raw, ".custom");

        Assert.Equal(raw, result);
    }
}
