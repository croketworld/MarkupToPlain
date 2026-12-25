using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.MediaWiki;

/// <summary>Reads a declared semantic subset of MediaWiki wikitext.</summary>
public sealed class MediaWikiFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for MediaWiki wikitext.</summary>
    public static FormatDescriptor MediaWikiDescriptor { get; } = new(
        new FormatIdentifier("mediawiki"),
        "MediaWiki",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".wiki", ".mediawiki"],
        ["text/x-mediawiki"],
        "MediaWiki wikitext subset",
        "Supports section headings (=..======), bulleted/numbered lists, '''bold''', ''italic'', and [[page|label]] / [url label] links.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => MediaWikiDescriptor;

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
        var blocks = new MediaWikiParser(context, LineMarkupParser.SplitLines(MediaWikiParser.Prepare(text, context))).Parse();
        return LineMarkupResult.Create(blocks, context, Descriptor.Id, "ExternalContent", "External content is ignored.");
    }
}