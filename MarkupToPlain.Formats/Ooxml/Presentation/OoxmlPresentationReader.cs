using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Ooxml.Word;
using MarkupToPlain.Formats.Packages;

namespace MarkupToPlain.Formats.Ooxml.Presentation;

/// <summary>Reads OOXML PresentationML (.pptx) slide decks, text, tables, and speaker notes safely.</summary>
public sealed class OoxmlPresentationReader : IFormatReader
{
    private static readonly XNamespace PmlNs = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace ANs = "http://schemas.openxmlformats.org/drawingml/2006/main";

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

        var (package, diagnostics) = await SafePackageReader
            .OpenAsync(input.Stream, options.MaxInputBytes, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var diagList = new List<Diagnostic>(diagnostics);

        if (package is null)
        {
            return new FormatReadResult(null, diagList);
        }

        using var ownedPackage = package;
        var losses = new List<LossItem>();
        CheckVbaMacroLoss(ownedPackage, diagList, losses);

        var presDoc = await ownedPackage
            .ReadEntryXmlAsync("ppt/presentation.xml", options, diagList, cancellationToken)
            .ConfigureAwait(false);
        if (presDoc?.Root is null)
        {
            AddMissingPresentationDiagnosticIfNeeded(diagList);
            return new FormatReadResult(null, diagList, losses);
        }

        var rels = await OoxmlWordReader
            .ReadRelationshipsAsync(ownedPackage, "ppt/_rels/presentation.xml.rels", options, diagList, cancellationToken)
            .ConfigureAwait(false);
        var metadata = await OoxmlWordReader
            .ReadCoreMetadataAsync(ownedPackage, PptxDescriptor.Id, options, diagList, cancellationToken)
            .ConfigureAwait(false);

        var slidePaths = CollectSlidePaths(presDoc.Root, rels);
        var blocks = new List<BlockNode>();
        var skippedNotes = await ProcessSlidesAsync(ownedPackage, slidePaths, options, diagList, blocks, cancellationToken)
            .ConfigureAwait(false);

        if (skippedNotes > 0)
        {
            losses.Add(new LossItem("SpeakerNotes", "Speaker notes omitted because IncludeHiddenContent is false.", skippedNotes));
        }

        return new FormatReadResult(new Document(blocks, metadata), diagList, losses);
    }

    private static void CheckVbaMacroLoss(SafePackageReader package, List<Diagnostic> diagnostics, List<LossItem> losses)
    {
        if (!package.Entries.Any(static e => e.NormalizedPath.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        diagnostics.Add(new Diagnostic(
            DiagnosticCodes.ActiveContentIgnored,
            DiagnosticSeverity.Info,
            "Ignored embedded VBA macro project (vbaProject.bin); macros are never executed."));
        losses.Add(new LossItem("Macros", "Embedded VBA macro binary is stripped.", 1));
    }

    private static void AddMissingPresentationDiagnosticIfNeeded(List<Diagnostic> diagnostics)
    {
        if (diagnostics.Any(static d => d.Severity == DiagnosticSeverity.Error))
        {
            return;
        }

        diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, "PPTX package is missing 'ppt/presentation.xml'."));
    }

    private static List<string> CollectSlidePaths(XElement presRoot, IReadOnlyDictionary<string, string> rels)
    {
        var slidePaths = new List<string>();
        var sldIdLst = presRoot.Element(PmlNs + "sldIdLst");
        if (sldIdLst is null)
        {
            return slidePaths;
        }

        foreach (var sldId in sldIdLst.Elements(PmlNs + "sldId"))
        {
            AddSlidePathIfMapped(sldId, rels, slidePaths);
        }

        return slidePaths;
    }

    private static void AddSlidePathIfMapped(
        XElement sldId,
        IReadOnlyDictionary<string, string> rels,
        List<string> slidePaths)
    {
        var relId = sldId.Attribute(OoxmlWordReader.RNs + "id")?.Value;
        if (relId is null || !rels.TryGetValue(relId, out var target))
        {
            return;
        }

        var full = target.StartsWith("ppt/", StringComparison.OrdinalIgnoreCase)
            ? target.TrimStart('/')
            : string.Concat("ppt/", target.TrimStart('/'));
        slidePaths.Add(full);
    }

    private static async Task<int> ProcessSlidesAsync(
        SafePackageReader package,
        List<string> slidePaths,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        List<BlockNode> blocks,
        CancellationToken cancellationToken)
    {
        var skippedNotes = 0;
        for (var i = 0; i < slidePaths.Count; i++)
        {
            skippedNotes += await ProcessSingleSlideAsync(
                package,
                slidePaths[i],
                i + 1,
                options,
                diagnostics,
                blocks,
                cancellationToken).ConfigureAwait(false);
        }

        return skippedNotes;
    }

    private static async Task<int> ProcessSingleSlideAsync(
        SafePackageReader package,
        string slidePath,
        int slideNumber,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        List<BlockNode> blocks,
        CancellationToken cancellationToken)
    {
        var slideDoc = await package.ReadEntryXmlAsync(slidePath, options, diagnostics, cancellationToken).ConfigureAwait(false);
        if (slideDoc?.Root is null)
        {
            return 0;
        }

        var slideBlocks = ExtractSlideBlocks(slideDoc.Root);
        var skipped = await ProcessSlideNotesAsync(package, slidePath, options, diagnostics, slideBlocks, cancellationToken)
            .ConfigureAwait(false);

        blocks.Add(new SectionNode(slideBlocks, $"Slide {slideNumber.ToString(CultureInfo.InvariantCulture)}"));
        return skipped;
    }

    private static async Task<int> ProcessSlideNotesAsync(
        SafePackageReader package,
        string slidePath,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        List<BlockNode> slideBlocks,
        CancellationToken cancellationToken)
    {
        var slideFile = slidePath[(slidePath.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
        var notesRelPath = $"ppt/slides/_rels/{slideFile}.rels";
        var slideRels = await OoxmlWordReader
            .ReadRelationshipsAsync(package, notesRelPath, options, diagnostics, cancellationToken)
            .ConfigureAwait(false);

        var skippedNotes = 0;
        foreach (var relTarget in slideRels.Values)
        {
            skippedNotes += await ProcessNotesRelAsync(package, relTarget, options, diagnostics, slideBlocks, cancellationToken)
                .ConfigureAwait(false);
        }

        return skippedNotes;
    }

    private static async Task<int> ProcessNotesRelAsync(
        SafePackageReader package,
        string relTarget,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        List<BlockNode> slideBlocks,
        CancellationToken cancellationToken)
    {
        if (!relTarget.Contains("notesSlide", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var normalizedNotes = relTarget.StartsWith("../", StringComparison.Ordinal)
            ? string.Concat("ppt/", relTarget[3..])
            : relTarget.TrimStart('/');

        var notesDoc = await package.ReadEntryXmlAsync(normalizedNotes, options, diagnostics, cancellationToken).ConfigureAwait(false);
        if (notesDoc?.Root is null)
        {
            return 0;
        }

        var noteBlocks = ExtractSlideBlocks(notesDoc.Root);
        if (noteBlocks.Count == 0)
        {
            return 0;
        }

        if (options.IncludeHiddenContent)
        {
            slideBlocks.Add(new SectionNode(noteBlocks, "Speaker Notes"));
            return 0;
        }

        return 1;
    }

    private static List<BlockNode> ExtractSlideBlocks(XElement root)
    {
        var blocks = new List<BlockNode>();
        foreach (var sp in root.Descendants(PmlNs + "sp"))
        {
            ExtractShapeBlocks(sp, blocks);
        }

        foreach (var tbl in root.Descendants(ANs + "tbl"))
        {
            ExtractTableBlocks(tbl, blocks);
        }

        return blocks;
    }

    private static void ExtractShapeBlocks(XElement sp, List<BlockNode> blocks)
    {
        var isTitle = string.Equals(
            sp.Descendants(PmlNs + "ph").FirstOrDefault()?.Attribute("type")?.Value,
            "title",
            StringComparison.OrdinalIgnoreCase);

        foreach (var p in sp.Descendants(ANs + "p"))
        {
            isTitle = AddShapeParagraph(p, isTitle, blocks);
        }
    }

    private static bool AddShapeParagraph(XElement paragraph, bool isTitle, List<BlockNode> blocks)
    {
        var text = string.Concat(paragraph.Descendants(ANs + "t").Select(static t => t.Value)).Trim();
        if (text.Length == 0)
        {
            return isTitle;
        }

        if (isTitle)
        {
            blocks.Add(new HeadingNode(1, [new TextRunNode(text)]));
            return false;
        }

        blocks.Add(new ParagraphNode([new TextRunNode(text)]));
        return false;
    }

    private static void ExtractTableBlocks(XElement tbl, List<BlockNode> blocks)
    {
        var rows = new List<TableRowNode>();
        foreach (var tr in tbl.Elements(ANs + "tr"))
        {
            AddTableRowIfNonEmpty(tr, rows);
        }

        if (rows.Count > 0)
        {
            blocks.Add(new TableNode(rows));
        }
    }

    private static void AddTableRowIfNonEmpty(XElement tr, List<TableRowNode> rows)
    {
        var cells = new List<TableCellNode>();
        foreach (var tc in tr.Elements(ANs + "tc"))
        {
            var text = string.Concat(tc.Descendants(ANs + "t").Select(static t => t.Value)).Trim();
            cells.Add(new TableCellNode(text.Length > 0 ? [new ParagraphNode([new TextRunNode(text)])] : []));
        }

        if (cells.Count > 0)
        {
            rows.Add(new TableRowNode(cells, isHeader: rows.Count == 0));
        }
    }
}
