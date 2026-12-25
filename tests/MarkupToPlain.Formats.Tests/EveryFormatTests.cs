using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.Formats.Tests;

/// <summary>Checks the exact result of every text format, and that documents survive a round trip through every format that can be written.</summary>
public sealed class EveryFormatTests
{
    private const string Article =
        "# Faro de Ñandú\n\nTexto con **negrita**, *cursiva*, `código` y un [enlace](https://example.com/a).\n\n" +
        "## Datos\n\n- Uno\n- Dos\n  - Dos y medio\n\n1. Primero\n2. Segundo\n\n> Una cita\n\n" +
        "```\nx = 1 < 2\n```\n\n| Nombre | Edad |\n| --- | --- |\n| Ana | 30 |\n| Luis | 41 |";

    private readonly DocumentConversionEngine _engine = FormatCatalog.CreateDefaultEngine();

    /// <summary>Gets a small document of each format with the text that must come out.</summary>
    public static TheoryData<string, string, string> Samples => new()
    {
        { "markdown", "# Faro\n\nHola **mundo** y [enlace](https://example.com).\n\n- a\n- b", "Faro\n\nHola mundo y enlace (https://example.com).\n\n- a\n- b" },
        { "mdx", "import X from './x'\n\n# Faro\n\n<X a={1}>Hola</X>\n\nTotal **uno**", "Faro\n\nHola\n\nTotal uno" },
        { "html", "<html><head><title>t</title><style>p{}</style></head><body><h1>Faro</h1><p>Hola&nbsp;<b>mundo</b> &amp; más</p><script>x()</script><ul><li>a</li></ul></body></html>", "Faro\n\nHola\u00a0mundo & más\n\n- a" },
        { "xhtml", "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><p>Hola <em>mundo</em></p></body></html>", "Hola mundo" },
        { "asciidoc", "= Faro\n\nHola *mundo* y https://example.com[enlace].\n\n* a\n* b", "Faro\n\nHola mundo y enlace (https://example.com).\n\n- a\n- b" },
        { "rst", "Faro\n====\n\nHola **mundo** y `enlace <https://example.com>`_.\n\n- a\n- b", "Faro\n\nHola mundo y enlace (https://example.com).\n\n- a\n- b" },
        { "textile", "h1. Faro\n\nHola *mundo* y \"enlace\":https://example.com.\n\n* a\n* b", "Faro\n\nHola mundo y enlace (https://example.com).\n\n- a\n- b" },
        { "mediawiki", "= Faro =\n\nHola '''mundo''' y [https://example.com enlace].\n\n* a\n* b", "Faro\n\nHola mundo y enlace (https://example.com).\n\n- a\n- b" },
        { "org", "* Faro\n\nHola *mundo* y [[https://example.com][enlace]].\n\n- a\n- b", "Faro\n\nHola mundo y enlace (https://example.com).\n\n- a\n- b" },
        { "bbcode", "Hola [b]mundo[/b] y [url=https://example.com]enlace[/url].\n[list][*]a[*]b[/list]", "Hola mundo y enlace (https://example.com).\n\n- a\n- b" },
        { "latex", "\\documentclass{article}\n\\begin{document}\n\\section{Faro}\nHola \\textbf{mundo} \\& más.\n\\begin{itemize}\n\\item a\n\\item b\n\\end{itemize}\n\\end{document}", "Faro\n\nHola mundo & más.\n\n- a\n- b" },
        { "typst", "= Faro\n\nHola *mundo* y #link(\"https://example.com\")[enlace].\n\n- a\n- b", "Faro\n\nHola mundo y enlace (https://example.com).\n\n- a\n- b" },
        { "rtf", "{\\rtf1\\ansi\\ansicpg1252 Hola {\\b mundo} y espa\\'f1ol\\par Otra\\par}", "Hola mundo y español\n\nOtra" },
        { "json", "{\"a\":1.20,\"b\":[\"x\",\"y\"],\"c\":null}", "- a: 1.20\n- b:\n  - x\n  - y\n- c:" },
        { "jsonc", "{\n // nota\n \"url\": \"http://x.es/a\", /* otra */\n \"n\": 1,\n}", "- url: http://x.es/a\n- n: 1" },
        { "jsonl", "{\"id\":1,\"t\":\"uno\"}\n\n{\"id\":2,\"t\":\"dos\"}\n", "id t\n1 uno\n2 dos" },
        { "yaml", "a: \"1.0\"\nb: &x {c: dos}\nd: *x\n", "- a: 1.0\n- b:\n  - c: dos\n- d:\n  - c: dos" },
        { "toml", "a = \"uno\"\n[s]\np = [80, 443]\n", "- a: uno\n- s:\n  - p:\n    - 80\n    - 443" },
        { "ini", "; nota\nglobal=1\n[General]\nRuta=C:\\Temp\\x\n", "global = 1\n\nGeneral\nRuta = C:\\Temp\\x" },
        { "properties", "# nota\na.b=uno\nlargo=uno \\\n   dos\nuni=\\u00f1u\n", "a.b = uno\n\nlargo = uno dos\n\nuni = ñu" },
        { "csv", "id,nombre\n1,\"Ana, B\"\n", "id nombre\n1 Ana, B" },
        { "tsv", "id\tnombre\n1\tAna\n", "id nombre\n1 Ana" },
        { "xml", "<?xml version=\"1.0\"?><!-- c --><p>Uno &amp; <b>dos</b><![CDATA[<x>]]></p>", "p\nUno &\n\nb\ndos\n\n<x>" },
        { "docbook", "<article xmlns=\"http://docbook.org/ns/docbook\"><title>Faro</title><para>Hola <emphasis>mundo</emphasis>.</para></article>", "Faro\n\nHola mundo." },
        { "dita", "<topic id=\"t\"><title>Faro</title><body><p>Hola <b>mundo</b>.</p><ul><li>a</li></ul></body></topic>", "Faro\n\nHola mundo.\n\n- a" },
        { "jats", "<article><front><article-meta><title-group><article-title>Faro</article-title></title-group></article-meta></front><body><sec><title>Uno</title><p>Hola <bold>mundo</bold>.</p></sec></body></article>", "Faro\n\nUno\n\nHola mundo." },
        { "tei", "<TEI xmlns=\"http://www.tei-c.org/ns/1.0\"><text><body><head>Faro</head><p>Hola <hi>mundo</hi>.</p></body></text></TEI>", "Faro\n\nHola mundo." },
        { "opml", "<opml version=\"2.0\"><head><title>Faro</title></head><body><outline text=\"Uno\"><outline text=\"Dos\"/></outline></body></opml>", "Faro\n\n- Uno\n  - Dos" },
        { "svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"><title>Faro</title><script>x()</script><text>Hola <tspan>mundo</tspan></text></svg>", "Faro\n\nHola mundo" },
        { "mathml", "<math xmlns=\"http://www.w3.org/1998/Math/MathML\"><mfrac><mi>a</mi><mrow><mi>b</mi><mo>+</mo><mn>1</mn></mrow></mfrac></math>", "a/(b + 1)" },
        { "srt", "1\n00:00:01,000 --> 00:00:02,000\n<i>Hola</i> {\\an8}mundo\n", "[00:00:01,000 --> 00:00:02,000] Hola mundo" },
        { "webvtt", "WEBVTT\n\nNOTE nada\n\n00:01.000 --> 00:02.000 align:start\n<v Ana>Hola &amp; <b>adiós</b></v>\n", "[00:01.000 --> 00:02.000] Ana: Hola & adiós" }
    };

    /// <summary>Verifies the plain text of each format.</summary>
    [Theory]
    [MemberData(nameof(Samples))]
    public async Task PlainTextHasTheContentWithoutTheMarks(string format, string source, string expected)
    {
        var result = await ConvertAsync(format, source, "txt").ConfigureAwait(true);

        Assert.Equal(expected, result.Content!.ReplaceLineEndings("\n").TrimEnd());
    }

    /// <summary>Verifies that no format that can be read as text is left without a sample.</summary>
    [Fact]
    public void EveryTextFormatHasASample()
    {
        string[] packaged = ["docx", "epub", "odg", "odp", "ods", "odt", "pdf", "pptx", "xlsx"];
        var tested = Samples.Select(static row => (string)row[0]).Concat(packaged).Concat(["txt"]);

        var missing = FormatCatalog.CreateDefaultRegistry().GetDescriptors()
            .Select(static d => d.Id.Value)
            .Except(tested, StringComparer.OrdinalIgnoreCase);

        Assert.Empty(missing);
    }

    /// <summary>Verifies that a complete document comes back the same from each format.</summary>
    [Theory]
    [InlineData("markdown")]
    [InlineData("html")]
    [InlineData("asciidoc")]
    [InlineData("rst")]
    [InlineData("rtf")]
    [InlineData("odt")]
    public async Task DocumentsSurviveARoundTrip(string format)
    {
        using var input = FormatInput.FromText(Article, new FormatIdentifier("markdown"), "a.md");
        var written = await _engine.ConvertAsync(input, new FormatIdentifier(format)).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Succeeded, written.Status);

        using var stream = new MemoryStream(written.BinaryContent.ToArray());
        using var back = new FormatInput(stream, "a." + format, declaredFormat: new FormatIdentifier(format));
        var result = await _engine.ConvertAsync(back, new FormatIdentifier("markdown")).ConfigureAwait(true);

        Assert.Equal(Article, result.Content!.TrimEnd());
    }

    /// <summary>Verifies that data keeps its names, types and digits in each format that can hold them.</summary>
    [Theory]
    [InlineData("json")]
    [InlineData("yaml")]
    [InlineData("toml")]
    public async Task DataSurvivesARoundTrip(string format)
    {
        const string json = "{\"nombre\":\"Café\",\"código\":\"007\",\"sí\":true,\"n\":-1.5,\"vacío\":\"\",\"falso\":\"no\",\"texto\":\"dos\\nlíneas: \\\"x\\\" # y\",\"lista\":[1,2],\"hijo\":{\"a b\":\"1.0\"}}";
        var original = await ConvertAsync("json", json, "json").ConfigureAwait(true);
        var converted = await ConvertAsync("json", json, format).ConfigureAwait(true);

        var back = await ConvertAsync(format, converted.Content!, "json").ConfigureAwait(true);

        Assert.Equal(original.Content, back.Content);
    }

    private async Task<ConversionResult> ConvertAsync(string format, string source, string target)
    {
        using var input = FormatInput.FromText(source, new FormatIdentifier(format), "a." + format);
        var result = await _engine.ConvertAsync(input, new FormatIdentifier(target)).ConfigureAwait(true);
        Assert.True(result.Status is ConversionStatus.Succeeded or ConversionStatus.SucceededWithWarnings, string.Join('\n', result.Diagnostics.Select(static d => d.Message)));
        return result;
    }
}