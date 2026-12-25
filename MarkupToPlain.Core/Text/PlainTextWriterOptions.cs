using System;
using MarkupToPlain.Core.Conversion;

namespace MarkupToPlain.Core.Text;

/// <summary>Controls plain-text rendering details derived from <see cref="ConversionOptions"/>.</summary>
public sealed class PlainTextWriterOptions
{
    /// <summary>Gets or sets the rendering profile.</summary>
    public PlainTextProfile Profile { get; init; } = PlainTextProfile.Readable;

    /// <summary>Gets or sets whether link destination targets are rendered.</summary>
    public bool IncludeLinkTargets { get; init; } = true;

    /// <summary>Gets or sets whether image alternative text is rendered.</summary>
    public bool IncludeImageAlternatives { get; init; } = true;

    /// <summary>Gets or sets whether footnotes and endnotes are emitted.</summary>
    public bool IncludeFootnotes { get; init; } = true;

    /// <summary>Gets or sets whether document metadata headers are rendered.</summary>
    public bool IncludeMetadata { get; init; }

    /// <summary>Creates <see cref="PlainTextWriterOptions"/> from <see cref="ConversionOptions"/>.</summary>
    public static PlainTextWriterOptions FromConversionOptions(ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var profile = options.ResolveProfile() switch
        {
            ConversionProfile.Readable => PlainTextProfile.Readable,
            ConversionProfile.Accessible => PlainTextProfile.Accessible,
            ConversionProfile.Compact => PlainTextProfile.Compact,
            ConversionProfile.Verbatim => PlainTextProfile.Verbatim,
            _ => PlainTextProfile.Readable
        };

        return new PlainTextWriterOptions
        {
            Profile = profile,
            IncludeLinkTargets = options.IncludeLinkTargets,
            IncludeImageAlternatives = options.IncludeImageAlternatives,
            IncludeFootnotes = options.IncludeFootnotes,
            IncludeMetadata = options.IncludeMetadata
        };
    }
}
