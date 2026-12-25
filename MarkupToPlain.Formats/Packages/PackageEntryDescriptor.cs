using System;

namespace MarkupToPlain.Formats.Packages;

/// <summary>Describes a validated archive entry inside an open package.</summary>
public sealed class PackageEntryDescriptor
{
    /// <summary>Initializes a new <see cref="PackageEntryDescriptor"/>.</summary>
    public PackageEntryDescriptor(string normalizedPath, long compressedLength, long uncompressedLength)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedPath);
        NormalizedPath = normalizedPath;
        CompressedLength = compressedLength;
        UncompressedLength = uncompressedLength;
    }

    /// <summary>Gets the forward-slash normalized archive-relative path.</summary>
    public string NormalizedPath { get; }

    /// <summary>Gets the compressed entry size in bytes.</summary>
    public long CompressedLength { get; }

    /// <summary>Gets the declared uncompressed entry size in bytes.</summary>
    public long UncompressedLength { get; }
}
