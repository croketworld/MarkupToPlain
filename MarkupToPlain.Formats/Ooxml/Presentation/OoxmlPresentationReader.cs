using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Ooxml.Presentation;

/// <summary>Reads OOXML PresentationML (.pptx) slide decks, text, tables, and speaker notes safely.</summary>
public sealed class OoxmlPresentationReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for OOXML PresentationML (.pptx).</summary>
    public static FormatDescriptor PptxDescriptor { get; } = new(
        new FormatIdentifier("pptx"),
        "Office Open XML PowerPoint (PPTX)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".pptx"],
        ["application/vnd.openxmlformats-officedocument.presentationml.presentation"],
        "ECMA-376 PresentationML subset",
        "Extracts ordered slides, titles, text runs, DrawingML tables, and optional speaker notes (IncludeHiddenContent) without executing macros.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => PptxDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var (opened, diagnostics) = await OoxmlPackage.OpenAsync(input, options, cancellationToken).ConfigureAwait(false);
        if (opened is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        using var package = opened;
        var (root, path) = await package.ReadMainAsync("ppt/presentation.xml", "PPTX").ConfigureAwait(false);
        if (root is null)
        {
            return new FormatReadResult(null, diagnostics, package.Losses);
        }

        var relationships = await package.ReadRelationshipsAsync(path).ConfigureAwait(false);
        var blocks = new List<BlockNode>();
        var skipped = new SkippedContent();
        foreach (var slide in root.Descendants().Where(static e => e.Name.LocalName == "sldId"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = slide.Attributes().FirstOrDefault(static a => a.Name.LocalName == "id" && a.Name.Namespace != XNamespace.None)?.Value;
            if (id is not null && relationships.TryGetValue(id, out var relationship) &&
                await ReadSlideAsync(package, relationship.Target, options, skipped).ConfigureAwait(false) is { } content)
            {
                blocks.Add(new SectionNode(content));
            }
        }

        skipped.Report(package.Losses);
        var metadata = await package.ReadMetadataAsync(PptxDescriptor.Id).ConfigureAwait(false);
        return new FormatReadResult(new Document(blocks, metadata), diagnostics, package.Losses);
    }

    private static async Task<List<BlockNode>?> ReadSlideAsync(OoxmlPackage package, string path, ConversionOptions options, SkippedContent skipped)
    {
        var slide = await package.ReadAsync(path).ConfigureAwait(false);
        if (slide is null)
        {
            return null;
        }

        if (slide.Attribute("show")?.Value is "0" or "false" && !options.IncludeHiddenContent)
        {
            skipped.Slides++;
            return null;
        }

        var relationships = await package.ReadRelationshipsAsync(path).ConfigureAwait(false);
        var diagrams = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var (id, relationship) in relationships.Where(static r => r.Value.Type.EndsWith("/diagramData", StringComparison.Ordinal)))
        {
            if (await package.ReadAsync(relationship.Target).ConfigureAwait(false) is { } data)
            {
                diagrams[id] = data;
            }
        }

        var parser = new SlideParser(relationships, diagrams);
        var blocks = parser.Read(slide);
        skipped.Charts += parser.Charts;
        await AddNotesAsync(package, relationships, options, blocks, skipped).ConfigureAwait(false);
        return blocks;
    }

    private static async Task AddNotesAsync(
        OoxmlPackage package,
        Dictionary<string, OoxmlRelationship> relationships,
        ConversionOptions options,
        List<BlockNode> blocks,
        SkippedContent skipped)
    {
        var path = relationships.Values.FirstOrDefault(static r => r.Type.EndsWith("/notesSlide", StringComparison.Ordinal))?.Target;
        if (await package.ReadAsync(path).ConfigureAwait(false) is not { } notes)
        {
            return;
        }

        var parser = new SlideParser(await package.ReadRelationshipsAsync(path!).ConfigureAwait(false), new Dictionary<string, XElement>());
        var content = parser.Read(notes, onlyBody: true);
        if (content.Count == 0)
        {
            return;
        }

        if (options.IncludeHiddenContent)
        {
            blocks.Add(new SectionNode(content, "Speaker Notes"));
            return;
        }

        skipped.Notes++;
    }

    /// <summary>Counts what is left out, to tell the user.</summary>
    private sealed class SkippedContent
    {
        public int Notes { get; set; }

        public int Slides { get; set; }

        public int Charts { get; set; }

        public void Report(List<LossItem> losses)
        {
            if (Notes > 0)
            {
                losses.Add(new LossItem("SpeakerNotes", "Speaker notes omitted because IncludeHiddenContent is false.", Notes));
            }

            if (Slides > 0)
            {
                losses.Add(new LossItem("HiddenSlides", "Hidden slides omitted because IncludeHiddenContent is false.", Slides));
            }

            if (Charts > 0)
            {
                losses.Add(new LossItem("Charts", "Charts have no text of their own and are left out.", Charts));
            }
        }
    }
}
