using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Typst;

/// <summary>Reads a declared semantic subset of Typst documents without evaluating scripting or imports.</summary>
public sealed class TypstFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for Typst.</summary>
    public static FormatDescriptor TypstDescriptor { get; } = new(
        new FormatIdentifier("typst"),
        "Typst",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".typ"],
        ["text/x-typst"],
        "Typst subset",
        "Supports = headings, bulleted/numbered lists, fenced code, *strong*, _emphasis_, #link(...), and $math$. Scripting directives (#import/#include) are ignored.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => TypstDescriptor;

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
        var blocks = TypstParser.ParseDocument(context, text.ReplaceLineEndings("\n"));
        return LineMarkupResult.Create(blocks, context, Descriptor.Id, "ExternalImports", "External imports and includes are ignored.");
    }
}