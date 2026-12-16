using System.IO;
using System.Text;
using System.Threading.Tasks;
using MarkupToPlain.Core.Formats;
using Xunit;

namespace MarkupToPlain.Core.Tests.Formats;

/// <summary>Unit tests for format identifiers, descriptors, registry, and detection.</summary>
public sealed class FormatDescriptorsAndRegistryTests
{
    /// <summary>Verifies format descriptor normalization for extensions and media types.</summary>
    [Fact]
    public static void FormatDescriptorNormalizesExtensionsAndMediaTypes()
    {
        var descriptor = new FormatDescriptor(
            new FormatIdentifier("HTML"),
            "HTML5",
            FormatStatus.Stable,
            FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
            ["html", ".HTM"],
            ["text/html; charset=utf-8"]);

        Assert.Equal("HTML", descriptor.Id.Value);
        Assert.True(descriptor.SupportsExtension(".HTML"));
        Assert.True(descriptor.SupportsExtension("htm"));
        Assert.True(descriptor.SupportsMediaType("text/html; charset=UTF-8"));
        Assert.False(descriptor.SupportsExtension(".xml"));
    }

    /// <summary>Verifies format detector prioritizes explicit declaration and binary signatures.</summary>
    [Fact]
    public static async Task FormatDetectorDetectsExplicitAndSignatureFormatsAsync()
    {
        var registry = new FormatRegistry();
        registry.RegisterDescriptor(new FormatDescriptor(
            new FormatIdentifier("pdf"),
            "PDF",
            FormatStatus.Partial,
            FormatCapabilities.Read,
            [".pdf"],
            ["application/pdf"]));

        var detector = new FormatDetector(registry);

        using var pdfStream = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7\n"));
        using var pdfInput = new FormatInput(pdfStream, fileName: "wrong.txt", leaveOpen: true);
        var pdfResult = await detector.DetectAsync(pdfInput).ConfigureAwait(true);

        Assert.Equal("PDF", pdfResult.DetectedFormat?.Value);
        Assert.Equal(FormatDetectionConfidence.Signature, pdfResult.Confidence);

        using var textInput = FormatInput.FromText("{}", new FormatIdentifier("json"), "data.txt");
        var explicitResult = await detector.DetectAsync(textInput).ConfigureAwait(true);
        Assert.Equal("JSON", explicitResult.DetectedFormat?.Value);
        Assert.Equal(FormatDetectionConfidence.Explicit, explicitResult.Confidence);
    }
}
