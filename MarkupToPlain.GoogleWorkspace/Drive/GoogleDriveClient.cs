using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MarkupToPlain.GoogleWorkspace.Drive;

/// <summary>Communicates with Google Drive v3 APIs with bounded exports, transient retries, and cancellation.</summary>
public sealed class GoogleDriveClient
{
    /// <summary>Documented Google Drive native export size limit (10 MiB).</summary>
    public const long DefaultMaxExportBytes = 10 * 1024 * 1024;

    private static readonly Uri DefaultApiBase = new("https://www.googleapis.com/drive/v3/");
    private readonly HttpClient _httpClient;
    private readonly Uri _apiBase;

    /// <summary>Initializes a new <see cref="GoogleDriveClient"/>.</summary>
    public GoogleDriveClient(HttpClient httpClient, Uri? apiBase = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _httpClient = httpClient;
        _apiBase = apiBase ?? DefaultApiBase;
    }

    /// <summary>Lists files from Drive using paginated queries.</summary>
    public async Task<GoogleDriveFilePage> ListFilesAsync(
        string accessToken,
        string? query = null,
        string? pageToken = null,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        var clampedSize = Math.Clamp(pageSize, 1, 1000);
        var uriString = $"files?pageSize={clampedSize.ToString(CultureInfo.InvariantCulture)}&fields=nextPageToken,files(id,name,mimeType,size,modifiedTime)";

        if (!string.IsNullOrWhiteSpace(query))
        {
            uriString = string.Concat(uriString, "&q=", Uri.EscapeDataString(query));
        }

        if (!string.IsNullOrWhiteSpace(pageToken))
        {
            uriString = string.Concat(uriString, "&pageToken=", Uri.EscapeDataString(pageToken));
        }

        var json = await SendWithRetryStringAsync(new Uri(_apiBase, uriString), accessToken, cancellationToken).ConfigureAwait(false);
        return ParseFileListPage(json);
    }

    /// <summary>Retrieves metadata for a single file by identifier.</summary>
    public async Task<GoogleDriveFile> GetFileAsync(
        string accessToken,
        string fileId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileId);

        var endpoint = new Uri(_apiBase, $"files/{Uri.EscapeDataString(fileId)}?fields=id,name,mimeType,size,modifiedTime");
        var json = await SendWithRetryStringAsync(endpoint, accessToken, cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        return ParseDriveFile(doc.RootElement);
    }

    /// <summary>Queries Drive <c>about?fields=exportFormats</c> to discover server-supported export formats.</summary>
    public async Task<GoogleExportFormats> GetExportFormatsAsync(
        string accessToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        var endpoint = new Uri(_apiBase, "about?fields=exportFormats");
        var json = await SendWithRetryStringAsync(endpoint, accessToken, cancellationToken).ConfigureAwait(false);

        using var doc = JsonDocument.Parse(json);
        var map = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        if (doc.RootElement.TryGetProperty("exportFormats", out var exportProp) && exportProp.ValueKind == JsonValueKind.Object)
        {
            ReadExportFormatEntries(exportProp, map);
        }

        return new GoogleExportFormats(map);
    }

    private static void ReadExportFormatEntries(JsonElement exportProp, Dictionary<string, IReadOnlyList<string>> map)
    {
        foreach (var entry in exportProp.EnumerateObject())
        {
            map[entry.Name] = ReadExportMimeList(entry.Value);
        }
    }

    private static List<string> ReadExportMimeList(JsonElement value)
    {
        var list = new List<string>();
        if (value.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var item in value.EnumerateArray())
        {
            AddIfNonEmpty(list, item.GetString());
        }

        return list;
    }

    private static void AddIfNonEmpty(List<string> list, string? mime)
    {
        if (!string.IsNullOrWhiteSpace(mime))
        {
            list.Add(mime);
        }
    }

    /// <summary>Downloads a binary file (<c>alt=media</c>) or exports a native Google Workspace file (<c>export</c>) safely within byte limits.</summary>
    public async Task<byte[]> DownloadOrExportAsync(
        string accessToken,
        GoogleDriveFile file,
        string? exportMimeType,
        long maxBytes = DefaultMaxExportBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        ArgumentNullException.ThrowIfNull(file);
        if (maxBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBytes), maxBytes, "maxBytes must be positive.");
        }

        if (file.SizeBytes is long knownSize && knownSize > maxBytes)
        {
            throw new InvalidOperationException($"Drive file '{file.Name}' size ({knownSize} bytes) exceeds MaxExportBytes ({maxBytes}).");
        }

        var endpoint = BuildDownloadOrExportUri(file, exportMimeType);
        return await SendWithRetryBytesAsync(endpoint, accessToken, maxBytes, cancellationToken).ConfigureAwait(false);
    }

    private Uri BuildDownloadOrExportUri(GoogleDriveFile file, string? exportMimeType)
    {
        if (!file.IsNativeWorkspaceDocument)
        {
            return new Uri(_apiBase, $"files/{Uri.EscapeDataString(file.Id)}?alt=media");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(exportMimeType);
        return new Uri(_apiBase, $"files/{Uri.EscapeDataString(file.Id)}/export?mimeType={Uri.EscapeDataString(exportMimeType)}");
    }

    private async Task<string> SendWithRetryStringAsync(Uri endpoint, string accessToken, CancellationToken cancellationToken)
    {
        var bytes = await SendWithRetryBytesAsync(endpoint, accessToken, DefaultMaxExportBytes, cancellationToken).ConfigureAwait(false);
        return System.Text.Encoding.UTF8.GetString(bytes);
    }

    private async Task<byte[]> SendWithRetryBytesAsync(
        Uri endpoint,
        string accessToken,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        const int maxAttempts = 3;
        var attempt = 1;
        byte[]? bytes = null;
        while (bytes is null && attempt <= maxAttempts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bytes = await TrySendAttemptAsync(endpoint, accessToken, maxBytes, attempt < maxAttempts, attempt, cancellationToken).ConfigureAwait(false);
            attempt++;
        }

        return bytes ?? throw new HttpRequestException("Exceeded transient retry attempts communicating with Google Drive.");
    }

    private async Task<byte[]?> TrySendAttemptAsync(
        Uri endpoint,
        string accessToken,
        long maxBytes,
        bool canRetry,
        int attempt,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (IsTransientStatus(response.StatusCode) && canRetry)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), cancellationToken).ConfigureAwait(false);
            return null;
        }

        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await ReadBoundedAsync(stream, maxBytes, cancellationToken).ConfigureAwait(false);
    }

    private static bool IsTransientStatus(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.TooManyRequests
            or HttpStatusCode.InternalServerError
            or HttpStatusCode.BadGateway
            or HttpStatusCode.ServiceUnavailable
            or HttpStatusCode.GatewayTimeout;

    private static async Task<byte[]> ReadBoundedAsync(Stream stream, long maxBytes, CancellationToken cancellationToken)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        var read = await ReadBoundedChunkAsync(stream, ms, buffer, maxBytes, cancellationToken).ConfigureAwait(false);
        while (read > 0)
        {
            read = await ReadBoundedChunkAsync(stream, ms, buffer, maxBytes, cancellationToken).ConfigureAwait(false);
        }

        return ms.ToArray();
    }

    private static async Task<int> ReadBoundedChunkAsync(
        Stream stream,
        MemoryStream ms,
        byte[] buffer,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return 0;
        }

        if (ms.Length + read > maxBytes)
        {
            throw new InvalidOperationException($"Google Drive payload exceeded maximum allowed limit of {maxBytes} bytes.");
        }

        await ms.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        return read;
    }

    private static GoogleDriveFilePage ParseFileListPage(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var nextToken = root.TryGetProperty("nextPageToken", out var nextProp) ? nextProp.GetString() : null;
        var list = new List<GoogleDriveFile>();

        if (root.TryGetProperty("files", out var filesProp) && filesProp.ValueKind == JsonValueKind.Array)
        {
            AddParsedFiles(filesProp, list);
        }

        return new GoogleDriveFilePage(list, nextToken);
    }

    private static void AddParsedFiles(JsonElement filesProp, List<GoogleDriveFile> list)
    {
        foreach (var el in filesProp.EnumerateArray())
        {
            list.Add(ParseDriveFile(el));
        }
    }

    private static GoogleDriveFile ParseDriveFile(JsonElement el)
    {
        var id = el.GetProperty("id").GetString() ?? throw new InvalidOperationException("Drive file missing id.");
        var name = el.GetProperty("name").GetString() ?? id;
        var mime = el.GetProperty("mimeType").GetString() ?? "application/octet-stream";
        var size = ParseOptionalSize(el);
        var modified = ParseOptionalModifiedTime(el);

        return new GoogleDriveFile(id, name, mime, size, modified);
    }

    private static long? ParseOptionalSize(JsonElement el)
    {
        if (!el.TryGetProperty("size", out var sizeProp))
        {
            return null;
        }

        if (sizeProp.ValueKind == JsonValueKind.String &&
            long.TryParse(sizeProp.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        if (sizeProp.ValueKind == JsonValueKind.Number && sizeProp.TryGetInt64(out var num))
        {
            return num;
        }

        return null;
    }

    private static DateTimeOffset? ParseOptionalModifiedTime(JsonElement el)
    {
        if (el.TryGetProperty("modifiedTime", out var modProp) &&
            modProp.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(modProp.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt))
        {
            return dt;
        }

        return null;
    }
}
