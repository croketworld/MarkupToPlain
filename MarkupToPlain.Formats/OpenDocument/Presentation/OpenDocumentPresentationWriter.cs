using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.OpenDocument.Presentation;

/// <summary>Serializes sections or headings from an intermediate <see cref="Document"/> into OpenDocument Presentation (.odp).</summary>
public sealed class OpenDocumentPresentationWriter : IFormatWriter
{
    private const string OdpMimeType = "application/vnd.oasis.opendocument.presentation";
    private const int MaxLines = 20;
    private const double PageHeight = 15.75;

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OpenDocumentPresentationReader.OdpDescriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        return new LossReport([.. StructuredData.EstimateDataLoss(document)]);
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

        var slides = BuildSlides(DocumentContent.GetBlocks(document)).SelectMany(Divide).ToList();
        var notes = new DocumentNotes(document, options).All.ToArray();
        if (notes.Length > 0)
        {
            slides.AddRange(Divide([new ListNode(true, notes.Select(static n => new ListItemNode(n.Blocks)).ToArray())]));
        }

        var pages = slides.Select((blocks, index) => BuildPage(document, options, blocks, index + 1));
        await OpenDocumentMetadataHelper
            .WriteOdfPackageAsync(output.Stream, OdpMimeType, OpenDocumentXml.Content("presentation", pages, OpenDocumentXml.ContentStyles()), document.Metadata, cancellationToken, OpenDocumentXml.SlideStyles())
            .ConfigureAwait(false);
        return new FormatWriteResult(true);
    }

    /// <summary>A section or a main heading starts a new slide.</summary>
    private static List<List<BlockNode>> BuildSlides(IReadOnlyList<BlockNode> blocks)
    {
        var slides = new List<List<BlockNode>>();
        var current = new List<BlockNode>();
        Add(blocks);
        Flush();
        return slides.Count == 0 ? [[]] : slides;

        void Add(IReadOnlyList<BlockNode> content)
        {
            foreach (var block in content)
            {
                if (block is SectionNode section)
                {
                    Flush();
                    if (!string.IsNullOrWhiteSpace(section.Title))
                    {
                        current.Add(new HeadingNode(1, [new TextRunNode(section.Title)]));
                    }

                    Add(section.Children);
                    Flush();
                    continue;
                }

                // A section that begins with its own heading does not need a slide for each of them.
                if (block is HeadingNode { Level: <= 2 } heading && !(current is [HeadingNode previous] && CodeParagraph.PlainText(new StrongNode(previous.Inlines)) == CodeParagraph.PlainText(new StrongNode(heading.Inlines))))
                {
                    Flush();
                }
                else if (block is HeadingNode { Level: <= 2 })
                {
                    continue;
                }

                current.Add(block);
            }
        }

        void Flush()
        {
            if (current.Count > 0)
            {
                slides.Add([.. current]);
                current.Clear();
            }
        }
    }

    /// <summary>What does not fit in a slide goes on in the next one.</summary>
    private static IEnumerable<List<BlockNode>> Divide(List<BlockNode> slide)
    {
        var part = new List<BlockNode>();
        var lines = 0;
        foreach (var block in slide.SelectMany(Split))
        {
            var needed = CountLines(block);
            if (lines > 0 && lines + needed > MaxLines)
            {
                yield return part;
                part = [];
                lines = 0;
            }

            part.Add(block);
            lines += needed;
        }

        yield return part;
    }

    private static IEnumerable<BlockNode> Split(BlockNode block)
    {
        if (block is ListNode list && CountLines(block) > MaxLines)
        {
            return list.Items.Select((item, index) => new ListNode(list.IsOrdered, [item], list.StartNumber + index));
        }

        if (block is TableNode table && CountLines(block) > MaxLines)
        {
            return table.Rows.Chunk(MaxLines / 2).Select(static rows => new TableNode(rows));
        }

        return [block];
    }

    private static int CountLines(BlockNode block) =>
        block switch
        {
            CodeBlockNode code => code.Code.Count(static c => c == '\n') + 1,
            ListNode list => list.Items.Sum(static i => i.Children.Sum(CountLines)),
            BlockQuoteNode quote => quote.Children.Sum(CountLines),
            TableNode table => table.Rows.Sum(static r => r.Cells.Select(static c => c.Blocks.Sum(CountLines)).DefaultIfEmpty(1).Max()),
            _ => 1 + (block.EnumerateChildren().OfType<InlineNode>().Sum(static i => CodeParagraph.PlainText(i).Length) / 90)
        };

    private static XElement BuildPage(Document document, ConversionOptions options, List<BlockNode> blocks, int number)
    {
        var lines = Math.Max(1, blocks.Sum(CountLines));
        var builder = new OpenDocumentTextBuilder(document, options, lines <= 12 ? "Cuerpo18" : lines <= MaxLines ? "Cuerpo14" : "Cuerpo11");
        var page = new XElement(OpenDocumentMetadataHelper.DrawNs + "page",
            new XAttribute(OpenDocumentMetadataHelper.DrawNs + "name", "page" + OpenDocumentXml.Text(number)),
            new XAttribute(OpenDocumentMetadataHelper.DrawNs + "master-page-name", "Standard"));
        var top = 0.8;
        if (blocks is [HeadingNode title, ..])
        {
            page.Add(Frame(top, 2, new XElement(OpenDocumentMetadataHelper.DrawNs + "text-box", builder.Paragraph(title.Inlines, "Titulo")), "title"));
            blocks = [.. blocks.Skip(1)];
            top = 3.2;
        }

        // Text and tables take turns down the page, each with the height that its lines need.
        var groups = new List<List<BlockNode>>();
        foreach (var block in blocks)
        {
            if (block is TableNode || groups is [] or [.., [.., TableNode]])
            {
                groups.Add([]);
            }

            groups[^1].Add(block);
        }

        var unit = (PageHeight - top - 0.6) / Math.Max(12, groups.Sum(static g => g.Sum(CountLines)));
        foreach (var group in groups)
        {
            var height = unit * group.Sum(CountLines);
            page.Add(Frame(top, height, group is [TableNode table] ? builder.BuildTable(table) : new XElement(OpenDocumentMetadataHelper.DrawNs + "text-box", builder.Build(group)), null));
            top += height;
        }

        return page;
    }

    private static XElement Frame(double top, double height, XElement content, string? kind) =>
        new(OpenDocumentMetadataHelper.DrawNs + "frame",
            new XAttribute(OpenDocumentMetadataHelper.DrawNs + "style-name", "Caja"),
            kind is null ? null : new XAttribute(OpenDocumentMetadataHelper.PresentationNs + "class", kind),
            new XAttribute(OpenDocumentMetadataHelper.SvgNs + "x", "1.2cm"),
            new XAttribute(OpenDocumentMetadataHelper.SvgNs + "y", string.Create(CultureInfo.InvariantCulture, $"{top:0.##}cm")),
            new XAttribute(OpenDocumentMetadataHelper.SvgNs + "width", "25.6cm"),
            new XAttribute(OpenDocumentMetadataHelper.SvgNs + "height", string.Create(CultureInfo.InvariantCulture, $"{height:0.##}cm")),
            content);
}