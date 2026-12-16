using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.GoogleWorkspace.Drive;

/// <summary>Coordinates exporting native Google Workspace documents or downloading binary Drive files to compatible local formats.</summary>
public sealed class GoogleExportService
{
    private readonly GoogleDriveClient _client;
    private readonly FormatRegistry _registry;

    /// <summary>Initializes a new <see cref="GoogleExportService"/>.</summary>
    public GoogleExportService(GoogleDriveClient client, FormatRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(registry);
        _client = client;
        _registry = registry;
    }

    /// <summary>Downloads or exports a Google Drive file into a local format readable by <see cref="FormatRegistry"/>.</summary>
    public async Task<GoogleExportPayload> ExportFileAsync(
        string accessToken,
        string fileId,
        long maxExportBytes = GoogleDriveClient.DefaultMaxExportBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileId);

        var file = await _client.GetFileAsync(accessToken, fileId, cancellationToken).ConfigureAwait(false);
        var (resolvedMime, localFormat) = await ResolveTargetAsync(accessToken, file, cancellationToken).ConfigureAwait(false);
        var bytes = await _client.DownloadOrExportAsync(accessToken, file, resolvedMime, maxExportBytes, cancellationToken).ConfigureAwait(false);
        return new GoogleExportPayload(file, localFormat, resolvedMime, bytes);
    }

    private async Task<(string ResolvedMime, FormatIdentifier? LocalFormat)> ResolveTargetAsync(
        string accessToken,
        GoogleDriveFile file,
        CancellationToken cancellationToken)
    {
        if (file.IsNativeWorkspaceDocument)
        {
            var serverFormats = await _client.GetExportFormatsAsync(accessToken, cancellationToken).ConfigureAwait(false);
            var target = GoogleWorkspaceFormatMapper.ResolveExportTarget(file.MimeType, _registry, serverFormats);
            return (target.ExportMimeType, target.LocalFormatId);
        }

        var matches = _registry.FindByMediaType(file.MimeType);
        FormatIdentifier? localFormat = matches.Count == 1 ? matches[0].Id : null;
        return (file.MimeType, localFormat);
    }
}
