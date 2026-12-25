using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Resources;

namespace MarkupToPlain.Core.Formats;

/// <summary>Encapsulates an input stream and optional metadata for format detection, reading, and validation.</summary>
public sealed class FormatInput : IDisposable, IAsyncDisposable
{
    private const int DefaultBufferSize = 8192;
    private const long MinPositiveBytes = 1;

    private readonly bool _ownsStream;
    private bool _disposed;

    /// <summary>Initializes a new <see cref="FormatInput"/> from a stream.</summary>
    public FormatInput(
        Stream stream,
        string? fileName = null,
        string? declaredMediaType = null,
        FormatIdentifier? declaredFormat = null,
        Encoding? encoding = null,
        bool leaveOpen = true)
    {
        ArgumentNullException.ThrowIfNull(stream);
        Stream = stream;
        FileName = string.IsNullOrWhiteSpace(fileName) ? null : fileName.Trim();
        DeclaredMediaType = string.IsNullOrWhiteSpace(declaredMediaType) ? null : declaredMediaType.Trim();
        DeclaredFormat = declaredFormat;
        Encoding = encoding;
        _ownsStream = !leaveOpen;
    }

    /// <summary>Gets the underlying input stream.</summary>
    public Stream Stream { get; }

    /// <summary>Gets the optional logical file name.</summary>
    public string? FileName { get; }

    /// <summary>Gets the optional declared MIME media type.</summary>
    public string? DeclaredMediaType { get; }

    /// <summary>Gets the optional explicitly declared format identifier.</summary>
    public FormatIdentifier? DeclaredFormat { get; }

    /// <summary>Gets the optional explicit character encoding.</summary>
    public Encoding? Encoding { get; }

    /// <summary>Creates a <see cref="FormatInput"/> backed by an in-memory UTF-8 stream from text.</summary>
    public static FormatInput FromText(
        string content,
        FormatIdentifier? declaredFormat = null,
        string? fileName = null,
        string? declaredMediaType = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        var bytes = Encoding.UTF8.GetBytes(content);
        var stream = new MemoryStream(bytes, writable: false);
        try
        {
            return new FormatInput(stream, fileName, declaredMediaType, declaredFormat, Encoding.UTF8, leaveOpen: false);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Reads up to <paramref name="maxBytes"/> bytes from <see cref="Stream"/> while respecting cancellation.</summary>
    public async Task<ReadOnlyMemory<byte>> ReadBoundedBytesAsync(long maxBytes, CancellationToken cancellationToken = default)
    {
        if (maxBytes < MinPositiveBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBytes), maxBytes, CoreStrings.MaxBytesMustBePositive);
        }

        if (Stream.CanSeek)
        {
            Stream.Position = 0;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[DefaultBufferSize];
        var read = await ReadBoundedChunkAsync(buffer, chunk, maxBytes, cancellationToken).ConfigureAwait(false);
        while (read > 0)
        {
            read = await ReadBoundedChunkAsync(buffer, chunk, maxBytes, cancellationToken).ConfigureAwait(false);
        }

        if (Stream.CanSeek)
        {
            Stream.Position = 0;
        }

        return buffer.ToArray();
    }

    private async Task<int> ReadBoundedChunkAsync(
        MemoryStream buffer,
        byte[] chunk,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var read = await Stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return 0;
        }

        if (buffer.Length + read > maxBytes)
        {
            throw new InvalidOperationException(CoreStrings.Format(CoreStrings.InputExceededMaxAllowedBytes, maxBytes));
        }

        await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        return read;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsStream)
        {
            Stream.Dispose();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsStream)
        {
            await Stream.DisposeAsync().ConfigureAwait(false);
        }
    }
}
