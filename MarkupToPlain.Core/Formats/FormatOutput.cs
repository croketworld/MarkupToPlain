using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace MarkupToPlain.Core.Formats;

/// <summary>Encapsulates a destination stream and encoding configuration for format writers.</summary>
public sealed class FormatOutput : IDisposable, IAsyncDisposable
{
    private readonly bool _ownsStream;
    private bool _disposed;

    /// <summary>Initializes a new <see cref="FormatOutput"/>.</summary>
    public FormatOutput(
        Stream stream,
        FormatIdentifier targetFormat,
        Encoding? encoding = null,
        bool leaveOpen = true)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (targetFormat.IsEmpty)
        {
            throw new ArgumentException("Target format cannot be empty.", nameof(targetFormat));
        }

        Stream = stream;
        TargetFormat = targetFormat;
        Encoding = encoding ?? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        _ownsStream = !leaveOpen;
    }

    /// <summary>Gets the target output stream.</summary>
    public Stream Stream { get; }

    /// <summary>Gets the requested target format identifier.</summary>
    public FormatIdentifier TargetFormat { get; }

    /// <summary>Gets the output text encoding.</summary>
    public Encoding Encoding { get; }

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
