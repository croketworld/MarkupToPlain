using System;
using System.Collections.Generic;

namespace MarkupToPlain.GoogleWorkspace.Drive;

/// <summary>Represents a single page of Drive search results.</summary>
public sealed class GoogleDriveFilePage
{
    /// <summary>Initializes a new <see cref="GoogleDriveFilePage"/>.</summary>
    public GoogleDriveFilePage(IReadOnlyList<GoogleDriveFile> files, string? nextPageToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        Files = files;
        NextPageToken = nextPageToken;
    }

    /// <summary>Gets the files in this page.</summary>
    public IReadOnlyList<GoogleDriveFile> Files { get; }

    /// <summary>Gets the continuation token for the next page, if any.</summary>
    public string? NextPageToken { get; }
}
