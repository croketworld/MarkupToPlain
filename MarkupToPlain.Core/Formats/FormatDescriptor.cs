using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Resources;

namespace MarkupToPlain.Core.Formats;

/// <summary>Describes a document format, its identifiers, standards metadata, and capabilities.</summary>
public sealed class FormatDescriptor
{
    private const char ExtensionPrefixChar = '.';
    private const string ExtensionPrefix = ".";
    private const char MediaTypeSeparator = ';';

    /// <summary>Initializes a new <see cref="FormatDescriptor"/>.</summary>
    public FormatDescriptor(
        FormatIdentifier id,
        string displayName,
        FormatStatus status,
        FormatCapabilities capabilities,
        IReadOnlyList<string> extensions,
        IReadOnlyList<string> mediaTypes,
        string? standardVersion = null,
        string? notes = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException(CoreStrings.FormatIdentifierEmpty, nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentNullException.ThrowIfNull(extensions);
        ArgumentNullException.ThrowIfNull(mediaTypes);

        Id = id;
        DisplayName = displayName.Trim();
        Status = status;
        Capabilities = capabilities;
        Extensions = NormalizeExtensions(extensions);
        MediaTypes = NormalizeMediaTypes(mediaTypes);
        StandardVersion = string.IsNullOrWhiteSpace(standardVersion) ? null : standardVersion.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    /// <summary>Gets the canonical format identifier.</summary>
    public FormatIdentifier Id { get; }

    /// <summary>Gets the human-readable display name.</summary>
    public string DisplayName { get; }

    /// <summary>Gets the implementation maturity status.</summary>
    public FormatStatus Status { get; }

    /// <summary>Gets the declared operations supported for this format.</summary>
    public FormatCapabilities Capabilities { get; }

    /// <summary>Gets normalized file extensions associated with this format (leading dot).</summary>
    public IReadOnlyList<string> Extensions { get; }

    /// <summary>Gets normalized MIME media types associated with this format.</summary>
    public IReadOnlyList<string> MediaTypes { get; }

    /// <summary>Gets the target specification or standard version, if applicable.</summary>
    public string? StandardVersion { get; }

    /// <summary>Gets optional notes describing supported subsets or caveats.</summary>
    public string? Notes { get; }

    /// <summary>Returns whether the descriptor supports the specified file extension.</summary>
    public bool SupportsExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return false;
        }

        var normalized = NormalizeSingleExtension(extension).ToUpperInvariant();
        return Extensions.Any(ext => string.Equals(ext.ToUpperInvariant(), normalized, StringComparison.Ordinal));
    }

    /// <summary>Returns whether the descriptor declares the specified media type.</summary>
    public bool SupportsMediaType(string? mediaType)
    {
        if (string.IsNullOrWhiteSpace(mediaType))
        {
            return false;
        }

        var normalized = StripMediaTypeParameters(mediaType);
        return MediaTypes.Any(mt => string.Equals(mt, normalized, StringComparison.Ordinal));
    }

    private static string[] NormalizeExtensions(IReadOnlyList<string> raw) =>
        raw.Where(static value => !string.IsNullOrWhiteSpace(value))
            .Select(NormalizeSingleExtension)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static string NormalizeSingleExtension(string value)
    {
        var trimmed = value.Trim();
        return trimmed.StartsWith(ExtensionPrefixChar, StringComparison.Ordinal)
            ? trimmed
            : string.Concat(ExtensionPrefix, trimmed);
    }

    private static string[] NormalizeMediaTypes(IReadOnlyList<string> raw) =>
        raw.Where(static value => !string.IsNullOrWhiteSpace(value))
            .Select(StripMediaTypeParameters)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static string StripMediaTypeParameters(string mediaType)
    {
        var semicolon = mediaType.IndexOf(MediaTypeSeparator, StringComparison.Ordinal);
        var core = semicolon >= 0 ? mediaType[..semicolon] : mediaType;
        return core.Trim().ToUpperInvariant();
    }
}
