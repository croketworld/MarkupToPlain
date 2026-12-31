using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Formats.Xml;

namespace MarkupToPlain.Formats.Packages;

/// <summary>Provides bounded, Zip-Slip-safe and DTD-safe access to ZIP-packaged documents.</summary>
public sealed class SafePackageReader : IDisposable
{
    private const int DefaultBufferSize = 8192;
    private const long CopyEndOfStreamStatus = -1;
    private const long CopyLimitExceededStatus = -2;
    private const char ForwardSlash = '/';
    private const char BackSlash = '\\';
    private const char DriveSeparator = ':';
    private const char NullChar = '\0';
    private const string CurrentDirectorySegment = ".";
    private const string ParentDirectorySegment = "..";

    private readonly ZipArchive _archive;
    private readonly PackageReadOptions _options;
    private readonly Dictionary<string, ZipArchiveEntry> _entries;
    private long _totalBytesRead;
    private bool _disposed;

    private SafePackageReader(
        ZipArchive archive,
        PackageReadOptions options,
        Dictionary<string, ZipArchiveEntry> entries)
    {
        _archive = archive;
        _options = options;
        _entries = entries;
    }

    /// <summary>Gets the normalized descriptors for all validated entries in the package.</summary>
    public IReadOnlyList<PackageEntryDescriptor> Entries
    {
        get
        {
            var list = new List<PackageEntryDescriptor>(_entries.Count);
            foreach (var pair in _entries)
            {
                list.Add(new PackageEntryDescriptor(pair.Key, pair.Value.CompressedLength, pair.Value.Length));
            }
            return list;
        }
    }

    /// <summary>Opens and validates a ZIP package stream safely without extracting to disk.</summary>
    public static async Task<(SafePackageReader? Package, IReadOnlyList<Diagnostic> Diagnostics)> OpenAsync(
        Stream stream,
        long maxArchiveBytes,
        PackageReadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();

        var effectiveOptions = options ?? new PackageReadOptions();
        effectiveOptions.Validate();

        var diagnostics = new List<Diagnostic>();
        var bytes = await ReadBoundedBytesAsync(stream, maxArchiveBytes, cancellationToken).ConfigureAwait(false);
        if (bytes is null)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InputTooLarge,
                DiagnosticSeverity.Error,
                $"Package exceeded maximum compressed limit of {maxArchiveBytes} bytes."));
            return (null, diagnostics);
        }

        return (OpenPackageOrNull(bytes, effectiveOptions, diagnostics, cancellationToken), diagnostics);
    }

    private static SafePackageReader? OpenPackageOrNull(
        byte[] bytes,
        PackageReadOptions effectiveOptions,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var archive = OpenZipArchiveOrNull(bytes, diagnostics);
        try
        {
            var reader = archive is null
                ? null
                : CreateValidatedReaderOrNull(archive, effectiveOptions, diagnostics, cancellationToken);
            archive = reader is null ? archive : null;
            return reader;
        }
        finally
        {
            archive?.Dispose();
        }
    }

    private static SafePackageReader? CreateValidatedReaderOrNull(
        ZipArchive archive,
        PackageReadOptions effectiveOptions,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (archive.Entries.Count > effectiveOptions.MaxEntries)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.UnsafeArchiveEntry,
                DiagnosticSeverity.Error,
                $"Package contains {archive.Entries.Count} entries, exceeding MaxEntries ({effectiveOptions.MaxEntries})."));
            return null;
        }

        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        if (!RegisterAllEntries(archive, effectiveOptions, entries, diagnostics, cancellationToken))
        {
            return null;
        }

        return new SafePackageReader(archive, effectiveOptions, entries);
    }

    private static ZipArchive? OpenZipArchiveOrNull(byte[] bytes, List<Diagnostic> diagnostics)
    {
        var memory = new MemoryStream(bytes, writable: false);
        try
        {
            var archive = new ZipArchive(memory, ZipArchiveMode.Read, leaveOpen: false);
            // The list of files is read the first time that it is used, and that is where a damaged one fails.
            _ = archive.Entries.Count;
            return archive;
        }
        catch (InvalidDataException ex)
        {
            memory.Dispose();
            diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, ex.Message));
            return null;
        }
        catch
        {
            memory.Dispose();
            throw;
        }
    }

    private static bool RegisterAllEntries(
        ZipArchive archive,
        PackageReadOptions effectiveOptions,
        Dictionary<string, ZipArchiveEntry> entries,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        long declaredTotal = 0;
        var i = 0;
        while (i < archive.Entries.Count &&
               TryProcessArchiveEntry(archive.Entries[i], effectiveOptions, entries, diagnostics, ref declaredTotal, cancellationToken))
        {
            i++;
        }

        return i == archive.Entries.Count;
    }

    private static bool TryProcessArchiveEntry(
        ZipArchiveEntry entry,
        PackageReadOptions effectiveOptions,
        Dictionary<string, ZipArchiveEntry> entries,
        List<Diagnostic> diagnostics,
        ref long declaredTotal,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var error = TryRegisterArchiveEntry(entry, effectiveOptions, entries, ref declaredTotal);
        if (error is null)
        {
            return true;
        }

        diagnostics.Add(error);
        return false;
    }

    private static Diagnostic? TryRegisterArchiveEntry(
        ZipArchiveEntry entry,
        PackageReadOptions options,
        Dictionary<string, ZipArchiveEntry> entries,
        ref long declaredTotal)
    {
        if (entry.FullName.EndsWith(ForwardSlash, StringComparison.Ordinal) ||
            entry.FullName.EndsWith(BackSlash, StringComparison.Ordinal))
        {
            return null;
        }

        if (!TryNormalizeSafePath(entry.FullName, out var normalized))
        {
            return UnsafeEntryDiagnostic($"Rejected unsafe archive entry path '{entry.FullName}'.");
        }

        if (entries.ContainsKey(normalized) && options.RejectDuplicateEntries)
        {
            return UnsafeEntryDiagnostic($"Rejected duplicate archive entry path '{normalized}'.");
        }

        var limitError = ValidateEntrySizeAndRatio(entry, normalized, options, ref declaredTotal);
        if (limitError is not null)
        {
            return limitError;
        }

        entries[normalized] = entry;
        return null;
    }

    private static Diagnostic? ValidateEntrySizeAndRatio(
        ZipArchiveEntry entry,
        string normalized,
        PackageReadOptions options,
        ref long declaredTotal)
    {
        if (entry.Length > options.MaxEntryUncompressedBytes)
        {
            return UnsafeEntryDiagnostic($"Archive entry '{normalized}' size ({entry.Length} bytes) exceeds MaxEntryUncompressedBytes.");
        }

        if (ExceedsCompressionRatio(entry, options, out var ratio))
        {
            return UnsafeEntryDiagnostic($"Archive entry '{normalized}' compression ratio ({ratio:F1}x) exceeds safety limit.");
        }

        declaredTotal += entry.Length;
        return declaredTotal > options.MaxTotalUncompressedBytes
            ? UnsafeEntryDiagnostic($"Total declared uncompressed size ({declaredTotal} bytes) exceeds package safety limit.")
            : null;
    }

    private static bool ExceedsCompressionRatio(ZipArchiveEntry entry, PackageReadOptions options, out double ratio)
    {
        ratio = 0;
        if (entry.CompressedLength <= 0 || entry.Length <= 0)
        {
            return false;
        }

        ratio = (double)entry.Length / entry.CompressedLength;
        return ratio > options.MaxCompressionRatio;
    }

    private static Diagnostic UnsafeEntryDiagnostic(string message) =>
        new(DiagnosticCodes.UnsafeArchiveEntry, DiagnosticSeverity.Error, message);

    /// <summary>Returns whether a normalized entry path exists in the package.</summary>
    public bool ContainsEntry(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        return TryNormalizeSafePath(relativePath, out var normalized) && _entries.ContainsKey(normalized);
    }

    /// <summary>Reads a single package entry as UTF-8 text while enforcing byte limits and cancellation.</summary>
    public async Task<string?> ReadEntryTextAsync(
        string relativePath,
        Encoding? fallbackEncoding = null,
        CancellationToken cancellationToken = default)
    {
        var bytes = await ReadEntryBytesAsync(relativePath, cancellationToken).ConfigureAwait(false);
        if (bytes is null)
        {
            return null;
        }

        var encoding = fallbackEncoding ?? Encoding.UTF8;
        return encoding.GetString(bytes);
    }

    /// <summary>Reads and parses an XML entry safely with DTD prohibited.</summary>
    public async Task<XDocument?> ReadEntryXmlAsync(
        string relativePath,
        ConversionOptions options,
        ICollection<Diagnostic> diagnostics,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(diagnostics);

        var bytes = await ReadEntryBytesAsync(relativePath, cancellationToken).ConfigureAwait(false);
        if (bytes is null)
        {
            return null;
        }

        // Package parts are UTF-8 or UTF-16, and the byte order mark tells which.
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var xmlText = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        return XmlFormatReader.TryParseXml(xmlText, options, diagnostics);
    }

    /// <summary>Reads a single package entry into memory while tracking cumulative byte limits.</summary>
    public async Task<byte[]?> ReadEntryBytesAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!TryNormalizeSafePath(relativePath, out var normalized) || !_entries.TryGetValue(normalized, out var entry))
        {
            return null;
        }

        using var entryStream = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buffer = new byte[DefaultBufferSize];
        long entryRead = 0;

        int read;
        while ((read = await entryStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            entryRead += read;
            _totalBytesRead += read;
            ValidateDecompressedProgress(normalized, entry, entryRead);
            await ms.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return ms.ToArray();
    }

    private void ValidateDecompressedProgress(string normalized, ZipArchiveEntry entry, long entryRead)
    {
        if (entryRead > _options.MaxEntryUncompressedBytes || _totalBytesRead > _options.MaxTotalUncompressedBytes)
        {
            throw new InvalidOperationException($"Decompressed archive entry '{normalized}' exceeded safety byte limits.");
        }

        if (entry.CompressedLength > 0 && ((double)entryRead / entry.CompressedLength) > _options.MaxCompressionRatio)
        {
            throw new InvalidOperationException($"Decompressed archive entry '{normalized}' exceeded compression ratio limit.");
        }
    }

    /// <summary>Validates that a relative archive entry path cannot escape an extraction root.</summary>
    public static bool TryNormalizeSafePath(string rawPath, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return false;
        }

        var slashed = rawPath.Replace(BackSlash, ForwardSlash).Trim();
        if (slashed.StartsWith(ForwardSlash, StringComparison.Ordinal) ||
            (slashed.Length >= 2 && slashed[1] == DriveSeparator) ||
            slashed.Contains(NullChar, StringComparison.Ordinal))
        {
            return false;
        }

        var segments = slashed.Split(ForwardSlash, StringSplitOptions.RemoveEmptyEntries);
        var clean = CollectSafeSegments(segments);
        if (clean is null || clean.Count == 0)
        {
            return false;
        }

        normalized = string.Join(ForwardSlash, clean);
        return true;
    }

    private static List<string>? CollectSafeSegments(string[] segments)
    {
        var clean = new List<string>(segments.Length);
        var i = 0;
        while (i < segments.Length && TryAppendSegment(clean, segments[i]))
        {
            i++;
        }

        return i == segments.Length ? clean : null;
    }

    private static bool TryAppendSegment(List<string> clean, string segment)
    {
        if (string.Equals(segment, CurrentDirectorySegment, StringComparison.Ordinal))
        {
            return true;
        }

        if (string.Equals(segment, ParentDirectorySegment, StringComparison.Ordinal))
        {
            return false;
        }

        clean.Add(segment);
        return true;
    }

    private static async Task<byte[]?> ReadBoundedBytesAsync(
        Stream stream,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        if (stream.CanSeek)
        {
            stream.Position = 0;
        }

        using var ms = new MemoryStream();
        var buffer = new byte[DefaultBufferSize];
        long status = 0;

        while (status >= 0)
        {
            status = await TryCopyNextChunkAsync(stream, ms, buffer, maxBytes, status, cancellationToken).ConfigureAwait(false);
        }

        return status == CopyLimitExceededStatus ? null : ms.ToArray();
    }

    private static async Task<long> TryCopyNextChunkAsync(
        Stream stream,
        MemoryStream destination,
        byte[] buffer,
        long maxBytes,
        long total,
        CancellationToken cancellationToken)
    {
        var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return CopyEndOfStreamStatus;
        }

        var updatedTotal = total + read;
        if (updatedTotal > maxBytes)
        {
            return CopyLimitExceededStatus;
        }

        await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        return updatedTotal;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _archive.Dispose();
    }
}
