using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Textile;

/// <summary>Reads a declared semantic subset of Textile markup.</summary>
public sealed class TextileFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for Textile.</summary>
    public static FormatDescriptor TextileDescriptor { get; } = new(
        new FormatIdentifier("textile"),
        "Textile",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".textile"],
        ["text/x-textile"],
        "Textile subset",
        "Supports h1..h6, bq., bc., bulleted/numbered lists, and \"label\":target links.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => TextileDescriptor;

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
        var context = new LineMarkupContext(options);
        var blocks = new TextileParser(context, LineMarkupParser.SplitLines(text)).Parse();
        return LineMarkupResult.Create(blocks, context, Descriptor.Id, "ExternalContent", "External content is ignored.");
    }
}