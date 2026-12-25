using System;
using System.Linq;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.Formats.Tests;

/// <summary>Checks the details that data loses most often, and that every loss is reported.</summary>
public sealed class DataFidelityTests
{
    private readonly DocumentConversionEngine _engine = FormatCatalog.CreateDefaultEngine();

    /// <summary>Verifies the column separators that spreadsheets use in each language.</summary>
    [Theory]
    [InlineData("id;nota\n1;\"a;b\"\n")]
    [InlineData("id\tnota\n1\ta;b\n")]
    [InlineData("id|nota\n1|a;b\n")]
    [InlineData("sep=;\nid;nota\n1;\"a;b\"\n")]
    public async Task CsvFindsItsSeparator(string csv)
    {
        var result = await ConvertAsync("csv", csv, "json").ConfigureAwait(true);

        Assert.Equal("[\n  {\n    \"id\": \"1\",\n    \"nota\": \"a;b\"\n  }\n]", result.Content!.TrimEnd());
    }

    /// <summary>Verifies that numbers keep all their digits and each one has its own line.</summary>
    [Fact]
    public async Task JsonKeepsTheDigitsOfNumbers()
    {
        var result = await ConvertAsync("json", "{\"a\":[1.20,12345678901234567890,1e400]}", "json").ConfigureAwait(true);

        Assert.Equal("{\n  \"a\": [\n    1.20,\n    12345678901234567890,\n    1e400\n  ]\n}", result.Content!.TrimEnd());
    }

    /// <summary>Verifies that XML written as XML keeps attributes, namespaces and the order of its content.</summary>
    [Fact]
    public async Task XmlKeepsNamespacesAndMixedContent()
    {
        var result = await ConvertAsync("xml", "<a xmlns:x=\"urn:x\" x:n=\"1\"><p>uno <x:b>dos</x:b> tres</p></a>", "xml").ConfigureAwait(true);

        Assert.Contains("<a xmlns:x=\"urn:x\" x:n=\"1\">", result.Content, StringComparison.Ordinal);
        Assert.Contains("<p>uno <x:b>dos</x:b> tres</p>", result.Content, StringComparison.Ordinal);
        Assert.Empty(result.LossReport.Items);
    }

    /// <summary>Verifies that what each target cannot hold is reported.</summary>
    [Theory]
    [InlineData("xml", "<a xmlns=\"urn:x\"><b>1</b></a>", "json", "XmlNamespaces")]
    [InlineData("xml", "<a>uno <b>dos</b> tres</a>", "yaml", "MixedContent")]
    [InlineData("xml", "<a id=\"1\">uno</a>", "markdown", "XmlAttributes")]
    [InlineData("json", "{\"a\":null}", "toml", "NullValues")]
    [InlineData("markdown", "Hola **mundo**", "json", "InlineFormatting")]
    public async Task LossesAreReported(string format, string source, string target, string feature)
    {
        var result = await ConvertAsync(format, source, target).ConfigureAwait(true);

        Assert.Contains(feature, result.LossReport.Items.Select(static i => i.Feature));
    }

    private async Task<ConversionResult> ConvertAsync(string format, string source, string target)
    {
        using var input = FormatInput.FromText(source, new FormatIdentifier(format), "a." + format);
        var result = await _engine.ConvertAsync(input, new FormatIdentifier(target)).ConfigureAwait(true);
        Assert.True(result.Status is ConversionStatus.Succeeded or ConversionStatus.SucceededWithWarnings, string.Join('\n', result.Diagnostics.Select(static d => d.Message)));
        return result;
    }

    /// <summary>Verifies that the separators that the user asks for are used to read and to write.</summary>
    [Theory]
    [InlineData("#", null, "n#p\nAna, B#1,2")]
    [InlineData("#", "tab", "n\tp\nAna, B\t1,2")]
    [InlineData("#", "comma", "n,p\n\"Ana, B\",\"1,2\"")]
    public async Task RequestedDelimitersAreUsed(string delimiter, string? written, string expected)
    {
        var values = new System.Collections.Generic.Dictionary<string, string> { ["delimiter"] = delimiter };
        if (written is not null)
        {
            values["output-delimiter"] = written;
        }

        using var input = FormatInput.FromText("n#p\nAna, B#1,2\n", new FormatIdentifier("csv"), "a.csv");
        var result = await FormatCatalog.CreateDefaultEngine().ConvertAsync(input, new FormatIdentifier("csv"), new ConversionOptions { FormatOptions = values }).ConfigureAwait(true);
        Assert.Equal(expected, result.Content);
    }
}