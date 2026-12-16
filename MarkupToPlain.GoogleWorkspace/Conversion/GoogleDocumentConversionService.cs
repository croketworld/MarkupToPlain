using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Transformations;
using MarkupToPlain.GoogleWorkspace.Drive;

namespace MarkupToPlain.GoogleWorkspace.Conversion;

/// <summary>Bridges exported Google Drive files into <see cref="DocumentConversionEngine"/>.</summary>
public sealed class GoogleDocumentConversionService
{
    private readonly GoogleExportService _exportService;
    private readonly DocumentConversionEngine _engine;

    /// <summary>Initializes a new <see cref="GoogleDocumentConversionService"/>.</summary>
    public GoogleDocumentConversionService(GoogleExportService exportService, DocumentConversionEngine engine)
    {
        ArgumentNullException.ThrowIfNull(exportService);
        ArgumentNullException.ThrowIfNull(engine);
        _exportService = exportService;
        _engine = engine;
    }

    /// <summary>Fetches a Google Drive file, exports it to a compatible local format, and converts it to <paramref name="targetFormat"/>.</summary>
    public async Task<ConversionResult> ConvertDriveFileAsync(
        string accessToken,
        string fileId,
        FormatIdentifier targetFormat,
        ConversionOptions? options = null,
        TransformationPipeline? transformations = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileId);

        var maxBytes = options?.MaxInputBytes ?? GoogleDriveClient.DefaultMaxExportBytes;
        var payload = await _exportService.ExportFileAsync(accessToken, fileId, maxBytes, cancellationToken).ConfigureAwait(false);

        using var stream = new MemoryStream(payload.Content.ToArray(), writable: false);
        using var input = new FormatInput(
            stream,
            payload.SourceFile.Name,
            payload.ResolvedMediaType,
            payload.ResolvedFormat,
            leaveOpen: true);

        return await _engine.ConvertAsync(input, targetFormat, options, transformations, cancellationToken).ConfigureAwait(false);
    }
}
