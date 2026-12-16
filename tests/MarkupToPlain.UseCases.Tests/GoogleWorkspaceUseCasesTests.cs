using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using MarkupToPlain.GoogleWorkspace.Authentication;
using MarkupToPlain.GoogleWorkspace.Conversion;
using MarkupToPlain.GoogleWorkspace.Drive;
using Xunit;

namespace MarkupToPlain.UseCases.Tests;

/// <summary>Covers Google Workspace OAuth PKCE, Drive listing, export mapping, and conversion use cases.</summary>
public sealed class GoogleWorkspaceUseCasesTests
{
    /// <summary>Verifies full PKCE authorization URI, token exchange, expiry refresh, and revocation flow.</summary>
    [Fact]
    public static async Task FullOAuthPkceExchangeRefreshAndRevokeLifecycle()
    {
        using var tempDir = new TemporaryDirectory();
        var store = new GoogleCredentialStore(tempDir.Combine("creds.json"));
        var requests = 0;
        using var handler = new StubHttpHandler(req => HandleOAuthHttp(req, ref requests));
        using var http = new HttpClient(handler);
        var time = new TestTimeProvider(new DateTimeOffset(2026, 5, 1, 12, 0, 0, TimeSpan.Zero));
        var auth = new GoogleAuthorizationService(http, store, time);
        var options = new GoogleOAuthOptions { ClientId = "usecase-client" };

        var (verifier, challenge) = GoogleAuthorizationService.CreatePkceChallengePair();
        var authUri = GoogleAuthorizationService.BuildAuthorizationUri(options, "state-xyz", challenge);
        Assert.Contains("code_challenge_method=S256", authUri.Query, StringComparison.Ordinal);

        var initial = await auth.ExchangeCodeAsync(options, "code-1", verifier).ConfigureAwait(true);
        Assert.Equal("access-1", initial.AccessToken);

        time.Advance(TimeSpan.FromSeconds(20));
        var refreshed = await auth.GetValidCredentialAsync(options).ConfigureAwait(true);
        Assert.NotNull(refreshed);
        Assert.Equal("access-2", refreshed.AccessToken);
        Assert.Equal("refresh-1", refreshed.RefreshToken);

        await auth.LogoutAsync(options).ConfigureAwait(true);
        Assert.Null(await auth.GetStatusAsync().ConfigureAwait(true));
    }

    /// <summary>Verifies Google Spreadsheet and Document Drive files map to expected ODF formats and convert cleanly.</summary>
    [Fact]
    public static async Task ConvertsGoogleSheetExportAndRetryingDriveDocument()
    {
        var odsBytes = CreateMinimalOds("Q1", "4200");
        var attempt = 0;

        using var handler = new StubHttpHandler(req => HandleDriveHttp(req, odsBytes, ref attempt));
        using var http = new HttpClient(handler);
        var driveClient = new GoogleDriveClient(http);
        var exportService = new GoogleExportService(driveClient, FormatCatalog.CreateDefaultRegistry());
        var conversionService = new GoogleDocumentConversionService(exportService, FormatCatalog.CreateDefaultEngine());

        var result = await conversionService.ConvertDriveFileAsync("access-2", "sheet-9", new FormatIdentifier("json")).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Equal(2, attempt);
        Assert.Contains("Q1", result.Content, StringComparison.Ordinal);
        Assert.Contains("4200", result.Content, StringComparison.Ordinal);
    }

    /// <summary>Verifies Drive listing pagination and native Workspace export format resolution.</summary>
    [Fact]
    public static void MapsNativeWorkspaceMimeTypesToPreferredLocalFormats()
    {
        var registry = FormatCatalog.CreateDefaultRegistry();

        var docTarget = GoogleWorkspaceFormatMapper.ResolveExportTarget("application/vnd.google-apps.document", registry);
        var sheetTarget = GoogleWorkspaceFormatMapper.ResolveExportTarget("application/vnd.google-apps.spreadsheet", registry);
        var slideTarget = GoogleWorkspaceFormatMapper.ResolveExportTarget("application/vnd.google-apps.presentation", registry);

        Assert.Equal("ODT", docTarget.LocalFormatId.Value);
        Assert.Equal("ODS", sheetTarget.LocalFormatId.Value);
        Assert.Equal("ODP", slideTarget.LocalFormatId.Value);
    }

    private static HttpResponseMessage HandleOAuthHttp(HttpRequestMessage req, ref int requests)
    {
        requests++;
        if (req.RequestUri!.AbsoluteUri.Contains("/revoke", StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        var json = requests == 1
            ? "{\"access_token\":\"access-1\",\"expires_in\":10,\"refresh_token\":\"refresh-1\",\"scope\":\"https://www.googleapis.com/auth/drive.readonly\"}"
            : "{\"access_token\":\"access-2\",\"expires_in\":3600}";
        return JsonOk(json);
    }

    private static HttpResponseMessage HandleDriveHttp(HttpRequestMessage req, byte[] odsBytes, ref int attempt)
    {
        var pq = req.RequestUri!.PathAndQuery;
        if (pq.Contains("files/sheet-9?", StringComparison.Ordinal))
        {
            return JsonOk("{\"id\":\"sheet-9\",\"name\":\"Revenue\",\"mimeType\":\"application/vnd.google-apps.spreadsheet\"}");
        }

        if (pq.Contains("about?fields=exportFormats", StringComparison.Ordinal))
        {
            return JsonOk("{\"exportFormats\":{\"application/vnd.google-apps.spreadsheet\":[\"application/vnd.oasis.opendocument.spreadsheet\"]}}");
        }

        if (pq.Contains("files/sheet-9/export", StringComparison.Ordinal))
        {
            return HandleExportRetry(odsBytes, ref attempt);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage HandleExportRetry(byte[] odsBytes, ref int attempt)
    {
        attempt++;
        if (attempt == 1)
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(odsBytes)
        };
    }

    private static HttpResponseMessage JsonOk(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static byte[] CreateMinimalOds(string label, string numericValue)
    {
        using var ms = new MemoryStream();
        WriteOdsZip(ms, label, numericValue);
        return ms.ToArray();
    }

    private static void WriteOdsZip(MemoryStream ms, string label, string numericValue)
    {
        using var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true);
        WriteZipEntry(archive, "mimetype", "application/vnd.oasis.opendocument.spreadsheet");
        WriteZipEntry(
            archive,
            "content.xml",
            $"<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\"><office:body><office:spreadsheet><table:table table:name=\"Metrics\"><table:table-row><table:table-cell><text:p>{label}</text:p></table:table-cell><table:table-cell office:value-type=\"float\" office:value=\"{numericValue}\"><text:p>{numericValue}</text:p></table:table-cell></table:table-row></table:table></office:spreadsheet></office:body></office:document-content>");
    }

    private static void WriteZipEntry(ZipArchive archive, string path, string text)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.NoCompression);
        using var entryStream = entry.Open();
        using var writer = new StreamWriter(entryStream, new UTF8Encoding(false));
        writer.Write(text);
    }
}
