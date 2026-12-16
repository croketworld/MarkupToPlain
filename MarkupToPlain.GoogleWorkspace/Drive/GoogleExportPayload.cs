using System;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.GoogleWorkspace.Drive;

/// <summary>Represents the downloaded/exported payload ready to enter the local conversion pipeline.</summary>
public sealed class GoogleExportPayload
{
    /// <summary>Initializes a new <see cref="GoogleExportPayload"/>.</summary>
    public GoogleExportPayload(
        GoogleDriveFile sourceFile,
        FormatIdentifier? resolvedFormat,
        string resolvedMediaType,
        byte[] content)
    {
        ArgumentNullException.ThrowIfNull(sourceFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(resolvedMediaType);
        ArgumentNullException.ThrowIfNull(content);

        SourceFile = sourceFile;
        ResolvedFormat = resolvedFormat;
        ResolvedMediaType = resolvedMediaType;
        Content = content;
    }

    /// <summary>Gets the originating Google Drive file metadata.</summary>
    public GoogleDriveFile SourceFile { get; }

    /// <summary>Gets the resolved local <see cref="FormatIdentifier"/> if known.</summary>
    public FormatIdentifier? ResolvedFormat { get; }

    /// <summary>Gets the MIME type of the exported or downloaded stream.</summary>
    public string ResolvedMediaType { get; }

    /// <summary>Gets the exported or downloaded payload bytes.</summary>
    public ReadOnlyMemory<byte> Content { get; }
}
