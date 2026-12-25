using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.ReStructuredText;

/// <summary>Reads a semantic subset of reStructuredText without executing directives or file includes.</summary>
public sealed class ReStructuredTextFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for reStructuredText.</summary>
    public static FormatDescriptor RstDescriptor { get; } = new(
        new FormatIdentifier("rst"),
        "reStructuredText",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".rst", ".rest"],
        ["text/x-rst"],
        "reStructuredText subset",
        "Supports underlined/overlined headings, paragraphs, lists, code-block directives, admonitions, and basic inline markup. External include/raw directives are ignored.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => RstDescriptor;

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
        var blocks = new ReStructuredTextParser(context, LineMarkupParser.SplitLines(text)).Parse();
        return LineMarkupResult.Create(blocks, context, Descriptor.Id, "Directives", "External include and raw directives are ignored.");
    }
}