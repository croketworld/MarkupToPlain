using System;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Rtf;

/// <summary>Reads Rich Text Format (RTF) using a stateful group and destination parser rather than regex stripping.</summary>
public sealed class RtfFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for RTF.</summary>
    public static FormatDescriptor RtfDescriptor { get; } = new(
        new FormatIdentifier("rtf"),
        "Rich Text Format (RTF)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".rtf"],
        ["application/rtf", "text/rtf"],
        "RTF 1.9 subset",
        "Reads headings, lists, tables, links, notes, and the text of any alphabet. Pictures and page layout are omitted.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => RtfDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var rtf = await FormatInputTextReader.ReadTextAsync(input, options, cancellationToken).ConfigureAwait(false);
        var trimmed = rtf.TrimStart();
        if (!trimmed.StartsWith("{\\rtf", StringComparison.OrdinalIgnoreCase))
        {
            return new FormatReadResult(null, [new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, "Input does not start with an RTF header ({\\rtf).")]);
        }

        return new RtfParser(trimmed, options).Read(RtfDescriptor.Id);
    }
}
