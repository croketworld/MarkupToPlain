using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.Formats.Tests;

/// <summary>Integration tests for structured data formats and priority cross-format conversion routes.</summary>
public sealed class StructuredDataFormatsTests
{
    private readonly DocumentConversionEngine _engine = FormatCatalog.CreateDefaultEngine();

    /// <summary>Verifies JSON to YAML and back to JSON preserves structured fields.</summary>
    [Fact]
    public async Task JsonRoundTripAndYamlCrossConversionPreserveStructure()
    {
        const string json = "{\"name\":\"MarkupToPlain\",\"count\":42,\"tags\":[\"net11\",\"cli\"]}";
        using var input = FormatInput.FromText(json, new FormatIdentifier("json"), "data.json");

        var toYaml = await _engine.ConvertAsync(input, new FormatIdentifier("yaml")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, toYaml.Status);
        Assert.Contains("name: MarkupToPlain", toYaml.Content, System.StringComparison.Ordinal);

        using var yamlInput = FormatInput.FromText(toYaml.Content!, new FormatIdentifier("yaml"), "data.yaml");
        var backToJson = await _engine.ConvertAsync(yamlInput, new FormatIdentifier("json")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, backToJson.Status);
        Assert.Contains("\"name\": \"MarkupToPlain\"", backToJson.Content, System.StringComparison.Ordinal);
    }

    /// <summary>Verifies TOML and JSON round-trip conversion preserves hierarchical keys.</summary>
    [Fact]
    public async Task TomlToJsonAndJsonToTomlRoundTripPreserveKeys()
    {
        const string toml = "title = \"Project\"\n[owner]\nname = \"CroketWorld\"\n";
        using var input = FormatInput.FromText(toml, new FormatIdentifier("toml"), "config.toml");

        var toJson = await _engine.ConvertAsync(input, new FormatIdentifier("json")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, toJson.Status);
        Assert.Contains("\"CroketWorld\"", toJson.Content, System.StringComparison.Ordinal);

        using var jsonInput = FormatInput.FromText(toJson.Content!, new FormatIdentifier("json"), "config.json");
        var backToToml = await _engine.ConvertAsync(jsonInput, new FormatIdentifier("toml")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, backToToml.Status);
        Assert.Contains("CroketWorld", backToToml.Content, System.StringComparison.Ordinal);
    }

    /// <summary>Verifies CSV parsing handles quoted multiline fields and exports to JSON and TSV.</summary>
    [Fact]
    public async Task CsvHandlesQuotedMultilineFieldsAndConvertsToJsonAndTsv()
    {
        const string csv = "Name,Notes\r\n\"Ada, Lovelace\",\"Line1\nLine2\"\r\n";
        using var input = FormatInput.FromText(csv, new FormatIdentifier("csv"), "table.csv");

        var toJson = await _engine.ConvertAsync(input, new FormatIdentifier("json")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, toJson.Status);
        Assert.Contains("Ada, Lovelace", toJson.Content, System.StringComparison.Ordinal);

        using var tsvSource = FormatInput.FromText(csv, new FormatIdentifier("csv"), "table.csv");
        var toTsv = await _engine.ConvertAsync(tsvSource, new FormatIdentifier("tsv")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, toTsv.Status);
        Assert.Contains('\t', toTsv.Content!);
    }

    /// <summary>Verifies priority cross-format routes among XML, HTML, Markdown, and JSON succeed.</summary>
    [Fact]
    public async Task PriorityCrossFormatRoutesSucceed()
    {
        // XML -> HTML
        using var xmlInput = FormatInput.FromText("<note><to>User</to><body>Hi</body></note>", new FormatIdentifier("xml"));
        var xmlToHtml = await _engine.ConvertAsync(xmlInput, new FormatIdentifier("html")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, xmlToHtml.Status);
        Assert.Contains("User", xmlToHtml.Content, System.StringComparison.Ordinal);

        // HTML <-> Markdown
        using var htmlInput = FormatInput.FromText("<h2>Section</h2><p>Text with <em>emphasis</em>.</p>", new FormatIdentifier("html"));
        var htmlToMd = await _engine.ConvertAsync(htmlInput, new FormatIdentifier("markdown")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, htmlToMd.Status);
        Assert.Contains("## Section", htmlToMd.Content, System.StringComparison.Ordinal);
        Assert.Contains("*emphasis*", htmlToMd.Content, System.StringComparison.Ordinal);

        using var mdInput = FormatInput.FromText(htmlToMd.Content!, new FormatIdentifier("markdown"));
        var mdToHtml = await _engine.ConvertAsync(mdInput, new FormatIdentifier("html")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, mdToHtml.Status);
        Assert.Contains("<h2>", mdToHtml.Content, System.StringComparison.Ordinal);

        // HTML -> JSON
        using var htmlForJson = FormatInput.FromText("<h1>Title</h1><p>Body</p>", new FormatIdentifier("html"));
        var htmlToJson = await _engine.ConvertAsync(htmlForJson, new FormatIdentifier("json")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, htmlToJson.Status);
        Assert.Contains("\"blocks\"", htmlToJson.Content, System.StringComparison.Ordinal);
    }

    /// <summary>Verifies INI and Java .properties configuration files convert deterministically to JSON.</summary>
    [Fact]
    public async Task IniAndPropertiesConvertDeterministically()
    {
        const string ini = "[database]\nhost = localhost\nport = 5432\n";
        using var iniInput = FormatInput.FromText(ini, new FormatIdentifier("ini"), "app.ini");
        var iniToJson = await _engine.ConvertAsync(iniInput, new FormatIdentifier("json")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, iniToJson.Status);
        Assert.Contains("localhost", iniToJson.Content, System.StringComparison.Ordinal);

        const string props = "app.name=MarkupToPlain\napp.lang=en\\u002DGB\n";
        using var propInput = FormatInput.FromText(props, new FormatIdentifier("properties"), "app.properties");
        var propToJson = await _engine.ConvertAsync(propInput, new FormatIdentifier("json")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, propToJson.Status);
        Assert.Contains("en-GB", propToJson.Content, System.StringComparison.Ordinal);
    }
}
