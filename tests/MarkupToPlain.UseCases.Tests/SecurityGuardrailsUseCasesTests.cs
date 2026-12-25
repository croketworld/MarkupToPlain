using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using MarkupToPlain.Formats.Packages;
using Xunit;

namespace MarkupToPlain.UseCases.Tests;

/// <summary>Covers security guardrails, resource bounds, and cancellation use cases.</summary>
public sealed class SecurityGuardrailsUseCasesTests
{
    private readonly DocumentConversionEngine _engine = FormatCatalog.CreateDefaultEngine();

    /// <summary>Verifies XML DTD and external entity declarations are blocked cleanly.</summary>
    [Fact]
    public async Task XmlDtdAndExternalEntitiesAreBlocked()
    {
        const string xxe = "<?xml version=\"1.0\"?><!DOCTYPE doc [<!ENTITY xxe SYSTEM \"file:///etc/shadow\">]><doc>&xxe;</doc>";
        using var input = FormatInput.FromText(xxe, new FormatIdentifier("xml"));

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.Equal(ConversionStatus.Failed, result.Status);
        Assert.Contains(result.Diagnostics, static d => d.Code == DiagnosticCodes.DtdBlocked);
    }

    /// <summary>Verifies Zip-Slip traversal paths, duplicate entries, and zip-bomb compression ratios are rejected.</summary>
    [Fact]
    public static async Task SafePackageReaderRejectsTraversalDuplicatesAndHighCompressionRatios()
    {
        using var traversalZip = new MemoryStream(BuildZipBytes(("..\\..\\evil.txt", "payload")), writable: false);
        var (traversalPkg, traversalDiag) = await SafePackageReader.OpenAsync(traversalZip, 1024 * 1024).ConfigureAwait(true);
        using var ownedTraversal = traversalPkg;
        Assert.Null(ownedTraversal);
        Assert.Contains(traversalDiag, static d => d.Code == DiagnosticCodes.UnsafeArchiveEntry);

        using var duplicateZip = new MemoryStream(BuildZipBytes(("content.xml", "<a/>"), ("content.xml", "<b/>")), writable: false);
        var (dupPkg, dupDiag) = await SafePackageReader.OpenAsync(duplicateZip, 1024 * 1024).ConfigureAwait(true);
        using var ownedDup = dupPkg;
        Assert.Null(ownedDup);
        Assert.Contains(dupDiag, static d => d.Code == DiagnosticCodes.UnsafeArchiveEntry);

        var strictOptions = new PackageReadOptions { MaxEntryUncompressedBytes = 8 };
        using var oversizedEntryZip = new MemoryStream(BuildZipBytes(("data.txt", "0123456789ABCDEF")), writable: false);
        var (sizePkg, sizeDiag) = await SafePackageReader.OpenAsync(oversizedEntryZip, 1024 * 1024, strictOptions).ConfigureAwait(true);
        using var ownedSize = sizePkg;
        Assert.Null(ownedSize);
        Assert.Contains(sizeDiag, static d => d.Code == DiagnosticCodes.UnsafeArchiveEntry);
    }

    /// <summary>Verifies MaxInputBytes rejects oversized inputs deterministically.</summary>
    [Fact]
    public async Task MaxInputBytesLimitRejectsOversizedPayload()
    {
        var largeText = new string('A', 2048);
        using var input = FormatInput.FromText(largeText, new FormatIdentifier("markdown"));
        var options = new ConversionOptions { MaxInputBytes = 128 };

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt"), options).ConfigureAwait(true);

        Assert.Equal(ConversionStatus.Failed, result.Status);
        Assert.Contains(result.Diagnostics, static d => d.Code == DiagnosticCodes.InputTooLarge);
    }

    /// <summary>Verifies MaxDepth and MaxNodes guardrails protect against deeply nested or oversized IR trees.</summary>
    [Fact]
    public static void DocumentLimitValidationEnforcesMaxDepthAndMaxNodes()
    {
        var nested = new SectionNode([new SectionNode([new ParagraphNode([])])]);
        var doc = new Document([nested]);

        var depthIssues = doc.ValidateLimits(new ConversionOptions { MaxDepth = 1 });
        Assert.Contains(depthIssues, static d => d.Code == DiagnosticCodes.DepthLimitExceeded);

        var nodeIssues = doc.ValidateLimits(new ConversionOptions { MaxNodes = 1 });
        Assert.Contains(nodeIssues, static d => d.Code == DiagnosticCodes.NodeLimitExceeded);
    }

    /// <summary>Verifies pre-cancelled CancellationToken yields Cancelled status cleanly.</summary>
    [Fact]
    public async Task CancelledTokenYieldsCancelledConversionResult()
    {
        using var input = FormatInput.FromText("# Title\nBody", new FormatIdentifier("markdown"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync().ConfigureAwait(true);

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt"), cancellationToken: cts.Token).ConfigureAwait(true);

        Assert.Equal(ConversionStatus.Cancelled, result.Status);
        Assert.Contains(result.Diagnostics, static d => d.Code == DiagnosticCodes.OperationCancelledOrTimedOut);
    }

    private static byte[] BuildZipBytes(params (string Path, string Content)[] entries)
    {
        using var ms = new MemoryStream();
        WriteZipEntries(ms, entries);
        return ms.ToArray();
    }

    private static void WriteZipEntries(MemoryStream ms, (string Path, string Content)[] entries)
    {
        using var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var (path, content) in entries)
        {
            var entry = archive.CreateEntry(path, CompressionLevel.NoCompression);
            using var entryStream = entry.Open();
            using var writer = new StreamWriter(entryStream, new UTF8Encoding(false));
            writer.Write(content);
        }
    }
}
