using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.GoogleWorkspace.Drive;

/// <summary>Represents supported Drive export MIME mappings returned by the Google Drive <c>about</c> endpoint.</summary>
public sealed class GoogleExportFormats
{
    private readonly Dictionary<string, IReadOnlyList<string>> _formatsBySourceMime;

    /// <summary>Initializes a new <see cref="GoogleExportFormats"/>.</summary>
    public GoogleExportFormats(IReadOnlyDictionary<string, IReadOnlyList<string>> formatsBySourceMime)
    {
        ArgumentNullException.ThrowIfNull(formatsBySourceMime);
        var copy = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in formatsBySourceMime)
        {
            copy[pair.Key] = [.. pair.Value];
        }

        _formatsBySourceMime = copy;
    }

    /// <summary>Gets supported export MIME types keyed by source Workspace MIME type.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> FormatsBySourceMime => _formatsBySourceMime;

    /// <summary>Returns whether <paramref name="targetMimeType"/> is advertised for <paramref name="sourceMimeType"/>.</summary>
    public bool IsExportSupported(string sourceMimeType, string targetMimeType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceMimeType);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetMimeType);

        if (!_formatsBySourceMime.TryGetValue(sourceMimeType, out var targets))
        {
            return false;
        }

        return targets.Any(target => string.Equals(target, targetMimeType, StringComparison.OrdinalIgnoreCase));
    }
}
