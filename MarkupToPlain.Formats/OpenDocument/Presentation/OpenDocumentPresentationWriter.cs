using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Text;

namespace MarkupToPlain.Formats.OpenDocument.Presentation;

/// <summary>Serializes sections or headings from an intermediate <see cref="Document"/> into OpenDocument Presentation (.odp).</summary>
public sealed class OpenDocumentPresentationWriter : IFormatWriter
{
    private const string OdpMimeType = "application/vnd.oasis.opendocument.presentation";

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OpenDocumentPresentationReader.OdpDescriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        return LossReport.Empty;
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

        var presentation = new XElement(OpenDocumentMetadataHelper.OfficeNs + "presentation");
        var pages = BuildSlides(document.Blocks);

        for (var i = 0; i < pages.Count; i++)
        {
            presentation.Add(BuildSlideElement(i, pages[i], options));
        }

        var contentDoc = new XDocument(
            new XElement(OpenDocumentMetadataHelper.OfficeNs + "document-content",
                new XAttribute(XNamespace.Xmlns + "office", OpenDocumentMetadataHelper.OfficeNs.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "text", OpenDocumentMetadataHelper.TextNs.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "draw", OpenDocumentMetadataHelper.DrawNs.NamespaceName),
                new XAttribute(OpenDocumentMetadataHelper.OfficeNs + "version", "1.4"),
                new XElement(OpenDocumentMetadataHelper.OfficeNs + "body", presentation)));

        await OpenDocumentMetadataHelper
            .WriteOdfPackageAsync(output.Stream, OdpMimeType, contentDoc, document.Metadata, cancellationToken)
            .ConfigureAwait(false);

        return new FormatWriteResult(true);
    }

    private static XElement BuildSlideElement(
        int index,
        IReadOnlyList<BlockNode> blocks,
        ConversionOptions options)
    {
        var slideName = $"page{(index + 1).ToString(CultureInfo.InvariantCulture)}";
        var pageEl = new XElement(
            OpenDocumentMetadataHelper.DrawNs + "page",
            new XAttribute(OpenDocumentMetadataHelper.DrawNs + "name", slideName));

        var textBox = new XElement(OpenDocumentMetadataHelper.DrawNs + "text-box");
        var text = PlainTextWriter.Render(new Document(blocks), PlainTextWriterOptions.FromConversionOptions(options));
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        for (var lineIdx = 0; lineIdx < lines.Length; lineIdx++)
        {
            AppendParagraphIfNotBlank(textBox, lines[lineIdx]);
        }

        pageEl.Add(new XElement(OpenDocumentMetadataHelper.DrawNs + "frame", textBox));
        return pageEl;
    }

    private static void AppendParagraphIfNotBlank(XElement textBox, string line)
    {
        if (!string.IsNullOrWhiteSpace(line))
        {
            textBox.Add(new XElement(OpenDocumentMetadataHelper.TextNs + "p", line));
        }
    }

    private static List<IReadOnlyList<BlockNode>> BuildSlides(IReadOnlyList<BlockNode> blocks)
    {
        var slides = new List<IReadOnlyList<BlockNode>>();
        var current = new List<BlockNode>();

        for (var i = 0; i < blocks.Count; i++)
        {
            current = AppendSlideBlock(slides, current, blocks[i]);
        }

        if (current.Count > 0 || slides.Count == 0)
        {
            slides.Add(current);
        }

        return slides;
    }

    private static List<BlockNode> AppendSlideBlock(
        List<IReadOnlyList<BlockNode>> slides,
        List<BlockNode> current,
        BlockNode block)
    {
        if (block is SectionNode section)
        {
            FlushCurrentSlideIfNotEmpty(slides, current);
            slides.Add(section.Children);
            return [];
        }

        if (block is HeadingNode && current.Count > 0)
        {
            slides.Add(current);
            return [block];
        }

        current.Add(block);
        return current;
    }

    private static void FlushCurrentSlideIfNotEmpty(
        List<IReadOnlyList<BlockNode>> slides,
        List<BlockNode> current)
    {
        if (current.Count > 0)
        {
            slides.Add(current);
        }
    }
}
