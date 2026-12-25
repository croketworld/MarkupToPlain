using System;

namespace MarkupToPlain.Formats.Packages;

/// <summary>Configures safety limits for reading ZIP-packaged documents (ODF, OOXML, EPUB).</summary>
public sealed class PackageReadOptions
{
    private const int DefaultMaxEntries = 4096;
    private const long DefaultMaxTotalUncompressedBytes = 64 * 1024 * 1024;
    private const long DefaultMaxEntryBytes = 16 * 1024 * 1024;
    private const double DefaultMaxCompressionRatio = 100.0;

    /// <summary>Gets or sets the maximum number of entries permitted in the archive.</summary>
    public int MaxEntries { get; init; } = DefaultMaxEntries;

    /// <summary>Gets or sets the maximum total uncompressed byte size across all read entries.</summary>
    public long MaxTotalUncompressedBytes { get; init; } = DefaultMaxTotalUncompressedBytes;

    /// <summary>Gets or sets the maximum uncompressed byte size permitted for a single entry.</summary>
    public long MaxEntryUncompressedBytes { get; init; } = DefaultMaxEntryBytes;

    /// <summary>Gets or sets the maximum permitted uncompressed-to-compressed ratio for zip-bomb mitigation.</summary>
    public double MaxCompressionRatio { get; init; } = DefaultMaxCompressionRatio;

    /// <summary>Gets or sets whether duplicate normalized entry paths should reject the archive.</summary>
    public bool RejectDuplicateEntries { get; init; } = true;

    /// <summary>Validates option bounds.</summary>
    public void Validate()
    {
        if (MaxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxEntries), MaxEntries, "MaxEntries must be positive.");
        }

        if (MaxTotalUncompressedBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxTotalUncompressedBytes), MaxTotalUncompressedBytes, "MaxTotalUncompressedBytes must be positive.");
        }

        if (MaxEntryUncompressedBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxEntryUncompressedBytes), MaxEntryUncompressedBytes, "MaxEntryUncompressedBytes must be positive.");
        }

        if (MaxCompressionRatio <= 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxCompressionRatio), MaxCompressionRatio, "MaxCompressionRatio must exceed 1.0.");
        }
    }
}
