using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Resources;

namespace MarkupToPlain.Core.Text;

/// <summary>Renders an intermediate <see cref="Document"/> into deterministic plain text (<c>txt</c>).</summary>
public sealed partial class PlainTextWriter : IFormatWriter
{
    private const string FormatName = "TXT";
    private const string ExtensionTxt = ".txt";
    private const string MediaTypePlain = "text/plain";
    private const string StandardVersionRfc = "RFC 5147";
    private const string InlineEmphasisFeature = "InlineEmphasis";
    private const string TablesFeature = "Tables";
    private const string ImagesFeature = "Images";

    /// <summary>Gets the canonical format descriptor for plain text output.</summary>
    public static FormatDescriptor TxtDescriptor { get; } = new(
        new FormatIdentifier(FormatName),
        CoreStrings.PlainTextDisplayName,
        FormatStatus.Stable,
        FormatCapabilities.Write | FormatCapabilities.Clean,
        [ExtensionTxt],
        [MediaTypePlain],
        StandardVersionRfc,
        CoreStrings.PlainTextNotes);

    /// <inheritdoc />
    public FormatDescriptor Descriptor => TxtDescriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);

        var losses = new List<LossItem>();
        var emphasisCount = 0;
        var tableCount = 0;
        var imageCount = 0;

        CountVisualFeatures(document.Blocks, ref emphasisCount, ref tableCount, ref imageCount);

        if (emphasisCount > 0)
        {
            losses.Add(new LossItem(InlineEmphasisFeature, CoreStrings.LossInlineEmphasisReason, emphasisCount));
        }

        if (tableCount > 0)
        {
            losses.Add(new LossItem(TablesFeature, CoreStrings.LossTablesReason, tableCount));
        }

        if (imageCount > 0 && !options.IncludeImageAlternatives)
        {
            losses.Add(new LossItem(ImagesFeature, CoreStrings.LossImagesReason, imageCount));
        }

        return losses.Count == 0 ? LossReport.Empty : new LossReport(losses);
    }

    /// <inheritdoc />
    public async Task<FormatWriteResult> WriteAsync(
        Document document,
        FormatOutput output,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var writerOptions = PlainTextWriterOptions.FromConversionOptions(options);
        var rendered = Render(document, writerOptions);
        var bytes = output.Encoding.GetBytes(rendered);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        var loss = EstimateLoss(document, options);
        return new FormatWriteResult(true, rendered, null, loss.Items);
    }

    /// <summary>Renders <paramref name="document"/> directly to a plain-text string.</summary>
    public static string Render(Document document, PlainTextWriterOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var effective = options ?? new PlainTextWriterOptions();
        var builder = new StringBuilder();

        if (effective.IncludeMetadata)
        {
            AppendMetadata(builder, document.Metadata, effective);
        }

        AppendDocumentBody(builder, document, effective);

        if (effective.IncludeFootnotes)
        {
            AppendFootnotes(builder, CoreStrings.FootnotesHeading, document.Footnotes, effective);
            AppendEndnotes(builder, CoreStrings.EndnotesHeading, document.Endnotes, effective);
        }

        return NormalizeOutput(builder.ToString(), effective.Profile);
    }

    private static void AppendDocumentBody(
        StringBuilder builder,
        Document document,
        PlainTextWriterOptions effective)
    {
        if (document.Blocks.Count > 0)
        {
            RenderBlocks(builder, document.Blocks, effective, indentLevel: 0);
            return;
        }

        if (document.StructuredData is not null)
        {
            RenderStructuredValue(builder, document.StructuredData);
        }
    }

    [GeneratedRegex(@"[ \t]+")]
    private static partial Regex InlineWhitespaceRegex();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex MultipleBlankLinesRegex();
}
