using System;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Core.Conversion;

/// <summary>Represents a resolved conversion execution plan.</summary>
public sealed class ConversionPlan
{
    /// <summary>Initializes a new <see cref="ConversionPlan"/>.</summary>
    public ConversionPlan(
        FormatIdentifier sourceFormat,
        FormatIdentifier targetFormat,
        ConversionPath path,
        IFormatReader reader,
        IFormatWriter writer)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(writer);

        SourceFormat = sourceFormat;
        TargetFormat = targetFormat;
        Path = path;
        Reader = reader;
        Writer = writer;
    }

    /// <summary>Gets the resolved source format.</summary>
    public FormatIdentifier SourceFormat { get; }

    /// <summary>Gets the requested target format.</summary>
    public FormatIdentifier TargetFormat { get; }

    /// <summary>Gets the conversion path strategy.</summary>
    public ConversionPath Path { get; }

    /// <summary>Gets the selected format reader.</summary>
    public IFormatReader Reader { get; }

    /// <summary>Gets the selected format writer.</summary>
    public IFormatWriter Writer { get; }
}
