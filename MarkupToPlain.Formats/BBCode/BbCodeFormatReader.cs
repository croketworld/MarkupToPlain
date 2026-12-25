using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.BBCode;

/// <summary>Reads a declared semantic subset of forum BBCode.</summary>
public sealed class BbCodeFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for BBCode.</summary>
    public static FormatDescriptor BbCodeDescriptor { get; } = new(
        new FormatIdentifier("bbcode"),
        "BBCode",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".bbcode", ".bbc"],
        ["text/x-bbcode"],
        "BBCode subset",
        "Supports nested text styles, quotes, code, lists, tables, links, and images; colors, sizes, and alignment are dropped.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => BbCodeDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var text = await FormatInputTextReader.ReadTextAsync(input, options, cancellationToken).ConfigureAwait(false);
        var blocks = BbCodeParser.Parse(text.ReplaceLineEndings("\n"), options);
        return new FormatReadResult(new Document(blocks, new DocumentMetadata(sourceFormat: BbCodeDescriptor.Id)));
    }
}
