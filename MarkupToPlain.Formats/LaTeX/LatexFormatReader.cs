using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.LaTeX;

/// <summary>Reads a declared semantic subset of LaTeX documents without executing TeX macros or file inputs.</summary>
public sealed class LatexFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for LaTeX.</summary>
    public static FormatDescriptor LatexDescriptor { get; } = new(
        new FormatIdentifier("latex"),
        "LaTeX",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".tex", ".latex"],
        ["application/x-tex", "text/x-tex"],
        "LaTeX2e subset",
        "Extracts title, author, sectioning commands, itemize/enumerate lists, verbatim code, math spans, and basic inline styling. External \\input/\\include are ignored.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => LatexDescriptor;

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
        var blocks = LatexParser.ParseDocument(context, text.ReplaceLineEndings("\n"));
        return LineMarkupResult.Create(blocks, context, Descriptor.Id, "ExternalInputs", "LaTeX external file inclusion is disabled.");
    }
}