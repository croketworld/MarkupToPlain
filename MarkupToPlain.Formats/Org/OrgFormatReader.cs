using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Org;

/// <summary>Reads a declared semantic subset of Emacs Org mode documents without evaluating Babel code blocks.</summary>
public sealed class OrgFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for Org mode.</summary>
    public static FormatDescriptor OrgDescriptor { get; } = new(
        new FormatIdentifier("org"),
        "Org mode",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".org"],
        ["text/org"],
        "Org mode subset",
        "Supports headlines (*), properties (#+TITLE/#+AUTHOR), lists, #+BEGIN_SRC blocks, tables, links [[target][label]], and task checkboxes.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OrgDescriptor;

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
        var blocks = new OrgParser(context, LineMarkupParser.SplitLines(text)).Parse();
        return LineMarkupResult.Create(blocks, context, Descriptor.Id, "ExternalIncludes", "External #+INCLUDE files are ignored.");
    }
}