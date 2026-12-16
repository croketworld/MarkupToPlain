using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.UseCases.Tests;

/// <summary>Covers format detection priority, conflict warnings, and conversion routing use cases.</summary>
public sealed class FormatDetectionAndRoutingUseCasesTests
{
    private readonly FormatRegistry _registry = FormatCatalog.CreateDefaultRegistry();
    private readonly DocumentConversionEngine _engine = FormatCatalog.CreateDefaultEngine();

    /// <summary>Verifies explicit format declaration takes highest detection precedence.</summary>
    [Fact]
    public async Task ExplicitFormatOverridesFileNameAndContent()
    {
        using var input = FormatInput.FromText("plain body", new FormatIdentifier("markdown"), "notes.bin");

        var detection = await _engine.DetectAsync(input).ConfigureAwait(true);

        Assert.Equal(FormatDetectionConfidence.Explicit, detection.Confidence);
        Assert.Equal("MARKDOWN", detection.DetectedFormat?.Value);
        Assert.Empty(detection.Diagnostics);
    }

    /// <summary>Verifies binary signatures identify PDF, RTF, and packaged ZIP formats accurately.</summary>
    [Fact]
    public async Task DetectsPdfRtfAndPackagedOdtBySignature()
    {
        using var pdfInput = FormatInput.FromText("%PDF-1.7\n%sample", fileName: "blob.dat");
        var pdfDetection = await _engine.DetectAsync(pdfInput).ConfigureAwait(true);
        Assert.Equal(FormatDetectionConfidence.Signature, pdfDetection.Confidence);
        Assert.Equal("PDF", pdfDetection.DetectedFormat?.Value);

        using var rtfInput = FormatInput.FromText(@"{\rtf1\ansi Hello}", fileName: "blob.dat");
        var rtfDetection = await _engine.DetectAsync(rtfInput).ConfigureAwait(true);
        Assert.Equal(FormatDetectionConfidence.Signature, rtfDetection.Confidence);
        Assert.Equal("RTF", rtfDetection.DetectedFormat?.Value);

        using var odtStream = new MemoryStream(CreateZipWithMimeBytes("application/vnd.oasis.opendocument.text"), writable: false);
        using var odtInput = new FormatInput(odtStream, "archive.bin");
        var odtDetection = await _engine.DetectAsync(odtInput).ConfigureAwait(true);
        Assert.Equal(FormatDetectionConfidence.Signature, odtDetection.Confidence);
        Assert.Equal("ODT", odtDetection.DetectedFormat?.Value);
    }

    /// <summary>Verifies declared MIME type takes precedence while warning on content mismatch.</summary>
    [Fact]
    public async Task MediaTypeMismatchWithContentEmitsAmbiguityWarning()
    {
        using var input = FormatInput.FromText("{\"k\":1}", declaredMediaType: "text/csv");

        var detection = await _engine.DetectAsync(input).ConfigureAwait(true);

        Assert.Equal(FormatDetectionConfidence.MediaType, detection.Confidence);
        Assert.Equal("CSV", detection.DetectedFormat?.Value);
        Assert.Contains(detection.Diagnostics, static d => d.Code == DiagnosticCodes.FormatAmbiguous);
    }

    /// <summary>Verifies content sniffing identifies HTML, SVG, XML, JSON, and YAML without extensions.</summary>
    [Theory]
    [InlineData("<!DOCTYPE html><html><body>Hi</body></html>", "HTML")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>", "SVG")]
    [InlineData("<?xml version=\"1.0\"?><root/>", "XML")]
    [InlineData("{\"hello\":\"world\"}", "JSON")]
    [InlineData("---\ntitle: Doc\n", "YAML")]
    public async Task SniffsTextFormatsFromContentHeader(string content, string expectedFormat)
    {
        using var input = FormatInput.FromText(content);

        var detection = await _engine.DetectAsync(input).ConfigureAwait(true);

        Assert.Equal(FormatDetectionConfidence.Content, detection.Confidence);
        Assert.Equal(expectedFormat, detection.DetectedFormat?.Value);
    }

    /// <summary>Verifies unknown unrecognizable input produces an error diagnostic and unknown confidence.</summary>
    [Fact]
    public async Task UnrecognizableContentWithoutExtensionReturnsUnknown()
    {
        using var input = FormatInput.FromText("unstructured raw line");

        var detection = await _engine.DetectAsync(input).ConfigureAwait(true);

        Assert.Equal(FormatDetectionConfidence.Unknown, detection.Confidence);
        Assert.Null(detection.DetectedFormat);
        Assert.Contains(detection.Diagnostics, static d => d.Code == DiagnosticCodes.FormatUnknown);
    }

    /// <summary>Verifies planner builds valid IR routes and reports missing readers or writers cleanly.</summary>
    [Fact]
    public void PlannerResolvesSupportedRoutesAndDiagnosesUnsupportedRoutes()
    {
        var planner = new ConversionPlanner(_registry);

        var validPlan = planner.CreatePlan(new FormatIdentifier("markdown"), new FormatIdentifier("html"), out var okDiagnostics);
        Assert.NotNull(validPlan);
        Assert.Empty(okDiagnostics);
        Assert.Equal(ConversionPath.ViaIntermediateDocument, validPlan.Path);

        var badPlan = planner.CreatePlan(new FormatIdentifier("pdf"), new FormatIdentifier("docx"), out var failDiagnostics);
        Assert.Null(badPlan);
        Assert.Contains(failDiagnostics, static d => d.Code == DiagnosticCodes.UnsupportedConversionPath);
    }

    private static byte[] CreateZipWithMimeBytes(string mime)
    {
        using var ms = new MemoryStream();
        WriteMimeArchive(ms, mime);
        return ms.ToArray();
    }

    private static void WriteMimeArchive(MemoryStream ms, string mime)
    {
        using var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true);
        var entry = archive.CreateEntry("mimetype", CompressionLevel.NoCompression);
        using var entryStream = entry.Open();
        using var writer = new StreamWriter(entryStream, new UTF8Encoding(false));
        writer.Write(mime);
    }
}
