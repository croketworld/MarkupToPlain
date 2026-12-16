using System;

namespace MarkupToPlain.GoogleWorkspace.Drive;

/// <summary>Represents metadata for a Google Drive file or native Google Workspace document.</summary>
public sealed class GoogleDriveFile
{
    /// <summary>Initializes a new <see cref="GoogleDriveFile"/>.</summary>
    public GoogleDriveFile(
        string id,
        string name,
        string mimeType,
        long? sizeBytes = null,
        DateTimeOffset? modifiedTimeUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(mimeType);

        Id = id.Trim();
        Name = name.Trim();
        MimeType = mimeType.Trim();
        SizeBytes = sizeBytes;
        ModifiedTimeUtc = modifiedTimeUtc;
    }

    /// <summary>Gets the Google Drive file identifier.</summary>
    public string Id { get; }

    /// <summary>Gets the display file name.</summary>
    public string Name { get; }

    /// <summary>Gets the Drive MIME type.</summary>
    public string MimeType { get; }

    /// <summary>Gets the file size in bytes when applicable (null for native Workspace files).</summary>
    public long? SizeBytes { get; }

    /// <summary>Gets the last modification timestamp if available.</summary>
    public DateTimeOffset? ModifiedTimeUtc { get; }

    /// <summary>Gets whether this item is a native Google Workspace document.</summary>
    public bool IsNativeWorkspaceDocument =>
        MimeType.StartsWith("application/vnd.google-apps.", StringComparison.OrdinalIgnoreCase);
}
