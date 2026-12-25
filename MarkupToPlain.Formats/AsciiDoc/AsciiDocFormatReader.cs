using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.AsciiDoc;

/// <summary>Reads a declared semantic subset of AsciiDoc without executing extensions or external includes.</summary>
public sealed class AsciiDocFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for AsciiDoc.</summary>
    public static FormatDescriptor AsciiDocDescriptor { get; } = new(
        new FormatIdentifier("asciidoc"),
        "AsciiDoc",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".adoc", ".asciidoc", ".asc"],
        ["text/asciidoc"],
        "AsciiDoc subset",
        "Supports headings, attributes, paragraphs, lists, fenced blocks, quotes, tables, links, and inline styling. External include:: directives are ignored.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => AsciiDocDescriptor;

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
        var blocks = new AsciiDocParser(context, LineMarkupParser.SplitLines(text)).Parse();
        return LineMarkupResult.Create(blocks, context, Descriptor.Id, "ExternalIncludes", "External include:: directives and passthrough blocks are ignored.");
    }
}