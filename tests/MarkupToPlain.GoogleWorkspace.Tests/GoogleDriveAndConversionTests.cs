using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using MarkupToPlain.GoogleWorkspace.Conversion;
using MarkupToPlain.GoogleWorkspace.Drive;
using Xunit;

namespace MarkupToPlain.GoogleWorkspace.Tests;

/// <summary>Integration tests for Google Drive API client, retries, export mapping, and conversion.</summary>
public sealed class GoogleDriveAndConversionTests
{
    /// <summary>Verifies exported Google Docs convert end-to-end with transient retry handling.</summary>
    [Fact]
    public static async Task ConvertsExportedGoogleDocEndToEndToPlainTextWithTransientRetry()
    {
        var odtBytes = CreateMinimalOdt("Weekly Sync", "Agenda item one.");
        var exportAttempts = 0;

        using var handler = new StubHttpHandler(request => HandleDriveRequest(request, odtBytes, ref exportAttempts));

        using var http = new HttpClient(handler);
        var driveClient = new GoogleDriveClient(http);
        var engine = FormatCatalog.CreateDefaultEngine();
        var exportService = new GoogleExportService(driveClient, engine.Registry);
        var conversionService = new GoogleDocumentConversionService(exportService, engine);

        var result = await conversionService.ConvertDriveFileAsync(
            "valid-bearer-token",
            "doc-42",
            new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Equal(2, exportAttempts);
        Assert.Contains("Agenda item one.", result.Content, StringComparison.Ordinal);
    }

    /// <summary>Verifies file listing pagination and Workspace export target resolution.</summary>
    [Fact]
    public static async Task ListFilesReturnsPaginatedResultsAndMapsExportTarget()
    {
        using var handler = new StubHttpHandler(_ =>
            JsonResponse("{\"nextPageToken\":\"page-2\",\"files\":[{\"id\":\"1\",\"name\":\"Sheet\",\"mimeType\":\"application/vnd.google-apps.spreadsheet\"}]}"));

        using var http = new HttpClient(handler);
        var client = new GoogleDriveClient(http);

        var page = await client.ListFilesAsync("tok", "trashed = false").ConfigureAwait(true);
        Assert.Equal("page-2", page.NextPageToken);
        Assert.Single(page.Files);
        Assert.True(page.Files[0].IsNativeWorkspaceDocument);

        var registry = FormatCatalog.CreateDefaultRegistry();
        var target = GoogleWorkspaceFormatMapper.ResolveExportTarget(page.Files[0].MimeType, registry);
        Assert.Equal("ODS", target.LocalFormatId.Value);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static byte[] CreateMinimalOdt(string title, string paragraph)
    {
        using var ms = new MemoryStream();
        WriteOdtEntries(ms, title, paragraph);
        return ms.ToArray();
    }

    private static void WriteOdtEntries(MemoryStream ms, string title, string paragraph)
    {
        using var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true);
        WriteEntry(archive, "mimetype", "application/vnd.oasis.opendocument.text");
        WriteEntry(
            archive,
            "content.xml",
            $"<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\"><office:body><office:text><text:h text:outline-level=\"1\">{title}</text:h><text:p>{paragraph}</text:p></office:text></office:body></office:document-content>");
    }

    private static void WriteEntry(ZipArchive archive, string path, string text)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.NoCompression);
        using var entryStream = entry.Open();
        using var writer = new StreamWriter(entryStream, new UTF8Encoding(false));
        writer.Write(text);
    }

    private static HttpResponseMessage HandleDriveRequest(HttpRequestMessage request, byte[] odtBytes, ref int exportAttempts)
    {
        var path = request.RequestUri!.PathAndQuery;
        if (path.Contains("files/doc-42?", StringComparison.Ordinal))
        {
            return JsonResponse("{\"id\":\"doc-42\",\"name\":\"Weekly Sync\",\"mimeType\":\"application/vnd.google-apps.document\"}");
        }

        if (path.Contains("about?fields=exportFormats", StringComparison.Ordinal))
        {
            return JsonResponse("{\"exportFormats\":{\"application/vnd.google-apps.document\":[\"application/vnd.oasis.opendocument.text\",\"text/html\"]}}");
        }

        if (path.Contains("files/doc-42/export", StringComparison.Ordinal))
        {
            return HandleExportAttempt(odtBytes, ref exportAttempts);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage HandleExportAttempt(byte[] odtBytes, ref int exportAttempts)
    {
        exportAttempts++;
        if (exportAttempts == 1)
        {
            return new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        }

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(odtBytes)
        };
    }
}
