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
using MarkupToPlain.Formats.Packages;

namespace MarkupToPlain.Formats.OpenDocument.Text;

/// <summary>Reads OpenDocument Text (.odt, .ott) packages safely using <see cref="SafePackageReader"/>.</summary>
public sealed class OpenDocumentTextReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for OpenDocument Text.</summary>
    public static FormatDescriptor OdtDescriptor { get; } = new(
        new FormatIdentifier("odt"),
        "OpenDocument Text (ODT / OTT)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".odt", ".ott"],
        ["application/vnd.oasis.opendocument.text", "application/vnd.oasis.opendocument.text-template"],
        "ODF 1.4 (compatible with 1.2/1.3)",
        "Extracts headings, paragraphs, lists, tables, links, image descriptions, footnotes, endnotes, and metadata without executing macros.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => OdtDescriptor;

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
        CheckMacroEntries(ownedPackage, diagList, losses);

        var contentDoc = await ownedPackage
            .ReadEntryXmlAsync("content.xml", options, diagList, cancellationToken)
            .ConfigureAwait(false);
        if (contentDoc?.Root is null)
        {
            AddMissingContentDiagnosticIfNeeded(diagList);
            return new FormatReadResult(null, diagList, losses);
        }

        var metadata = await OpenDocumentMetadataHelper
            .ReadMetadataAsync(ownedPackage, OdtDescriptor.Id, options, diagList, cancellationToken)
            .ConfigureAwait(false);

        var blocks = new List<BlockNode>();
        var footnotes = new List<FootnoteNode>();
        var endnotes = new List<EndnoteNode>();

        var textBody = contentDoc.Root
            .Element(OpenDocumentMetadataHelper.OfficeNs + "body")?
            .Element(OpenDocumentMetadataHelper.OfficeNs + "text");

        if (textBody is not null)
        {
            ExtractContainerBlocks(textBody, blocks, footnotes, endnotes, options, depth: 0);
        }

        var doc = new Document(blocks, metadata, footnotes, endnotes);
        return new FormatReadResult(doc, diagList, losses);
    }

    private static void CheckMacroEntries(SafePackageReader package, List<Diagnostic> diagnostics, List<LossItem> losses)
    {
        var macroEntries = package.Entries
            .Count(static e => e.NormalizedPath.StartsWith("Basic/", StringComparison.OrdinalIgnoreCase) ||
                               e.NormalizedPath.StartsWith("Scripts/", StringComparison.OrdinalIgnoreCase));
        if (macroEntries <= 0)
        {
            return;
        }

        diagnostics.Add(new Diagnostic(
            DiagnosticCodes.ActiveContentIgnored,
            DiagnosticSeverity.Info,
            $"Ignored {macroEntries} script/macro archive entry(ies); macros are never executed."));
        losses.Add(new LossItem("Macros", "Embedded ODF Basic/Scripts entries are never executed.", macroEntries));
    }

    private static void AddMissingContentDiagnosticIfNeeded(List<Diagnostic> diagnostics)
    {
        if (diagnostics.Any(static d => d.Severity == DiagnosticSeverity.Error))
        {
            return;
        }

        diagnostics.Add(new Diagnostic(
            DiagnosticCodes.InvalidSyntax,
            DiagnosticSeverity.Error,
            "OpenDocument package is missing required 'content.xml'."));
    }

    internal static void ExtractContainerBlocks(
        XElement container,
        List<BlockNode> output,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options,
        int depth)
    {
        if (depth > options.MaxDepth)
        {
            return;
        }

        foreach (var child in container.Elements())
        {
            ProcessContainerChild(child, output, footnotes, endnotes, options, depth);
        }
    }

    private static void ProcessContainerChild(
        XElement child,
        List<BlockNode> output,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options,
        int depth)
    {
        var ns = child.Name.Namespace;
        var local = child.Name.LocalName;

        if (ns == OpenDocumentMetadataHelper.TextNs)
        {
            ExtractTextChild(child, local, output, footnotes, endnotes, options, depth);
            return;
        }

        if (ns == OpenDocumentMetadataHelper.TableNs && local == "table")
        {
            output.Add(ParseTable(child, footnotes, endnotes, options, depth + 1));
            return;
        }

        if (ns == OpenDocumentMetadataHelper.DrawNs && local == "frame")
        {
            output.AddRange(ExtractDrawFrameBlocks(child, footnotes, endnotes, options, depth + 1));
        }
    }

    private static void ExtractTextChild(
        XElement child,
        string local,
        List<BlockNode> output,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options,
        int depth)
    {
        if (local == "h")
        {
            var level = ParsePositiveIntAttribute(child.Attribute(OpenDocumentMetadataHelper.TextNs + "outline-level")?.Value, 1);
            output.Add(new HeadingNode(Math.Clamp(level, 1, 6), ExtractInlines(child, footnotes, endnotes)));
            return;
        }

        if (local == "p")
        {
            AddParagraphIfNonEmpty(child, output, footnotes, endnotes);
            return;
        }

        if (local == "list")
        {
            output.Add(ParseList(child, footnotes, endnotes, options, depth + 1));
            return;
        }

        if (local == "section")
        {
            AddSectionIfNonEmpty(child, output, footnotes, endnotes, options, depth);
        }
    }

    private static void AddParagraphIfNonEmpty(
        XElement child,
        List<BlockNode> output,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes)
    {
        var inlines = ExtractInlines(child, footnotes, endnotes);
        if (inlines.Count > 0)
        {
            output.Add(new ParagraphNode(inlines));
        }
    }

    private static void AddSectionIfNonEmpty(
        XElement child,
        List<BlockNode> output,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options,
        int depth)
    {
        var sectionBlocks = new List<BlockNode>();
        ExtractContainerBlocks(child, sectionBlocks, footnotes, endnotes, options, depth + 1);
        if (sectionBlocks.Count == 0)
        {
            return;
        }

        var name = child.Attribute(OpenDocumentMetadataHelper.TextNs + "name")?.Value;
        output.Add(new SectionNode(sectionBlocks, name));
    }

    internal static List<BlockNode> ExtractDrawFrameBlocks(
        XElement frame,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options,
        int depth)
    {
        var result = new List<BlockNode>();
        var svgTitle = frame.Element(OpenDocumentMetadataHelper.SvgNs + "title")?.Value;
        var svgDesc = frame.Element(OpenDocumentMetadataHelper.SvgNs + "desc")?.Value;
        var image = frame.Element(OpenDocumentMetadataHelper.DrawNs + "image");
        if (image is not null)
        {
            var href = image.Attribute(OpenDocumentMetadataHelper.XlinkNs + "href")?.Value ?? string.Empty;
            var alt = !string.IsNullOrWhiteSpace(svgTitle) ? svgTitle : svgDesc;
            result.Add(new ParagraphNode([new ImageNode(href, alt, svgDesc)]));
        }

        var textBox = frame.Element(OpenDocumentMetadataHelper.DrawNs + "text-box");
        if (textBox is not null)
        {
            ExtractContainerBlocks(textBox, result, footnotes, endnotes, options, depth + 1);
        }

        return result;
    }

    private static ListNode ParseList(
        XElement listElement,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options,
        int depth)
    {
        var items = new List<ListItemNode>();
        foreach (var li in listElement.Elements(OpenDocumentMetadataHelper.TextNs + "list-item"))
        {
            var itemBlocks = new List<BlockNode>();
            ExtractContainerBlocks(li, itemBlocks, footnotes, endnotes, options, depth + 1);
            items.Add(new ListItemNode(itemBlocks));
        }

        return new ListNode(isOrdered: false, items);
    }

    internal static TableNode ParseTable(
        XElement tableElement,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options,
        int depth)
    {
        var rows = new List<TableRowNode>();
        var headerRows = new HashSet<XElement>(
            tableElement.Elements(OpenDocumentMetadataHelper.TableNs + "table-header-rows")
                .SelectMany(static h => h.Elements(OpenDocumentMetadataHelper.TableNs + "table-row")));

        var allRows = tableElement.Descendants(OpenDocumentMetadataHelper.TableNs + "table-row")
            .Where(r => r.Ancestors(OpenDocumentMetadataHelper.TableNs + "table").FirstOrDefault() == tableElement);

        foreach (var rowEl in allRows)
        {
            ParseTableRow(rowEl, headerRows.Contains(rowEl), rows, footnotes, endnotes, options, depth);
        }

        var caption = tableElement.Attribute(OpenDocumentMetadataHelper.TableNs + "name")?.Value;
        return new TableNode(rows, caption);
    }

    private static void ParseTableRow(
        XElement rowEl,
        bool isHeader,
        List<TableRowNode> rows,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options,
        int depth)
    {
        var cells = new List<TableCellNode>();
        foreach (var cellEl in rowEl.Elements(OpenDocumentMetadataHelper.TableNs + "table-cell"))
        {
            cells.Add(ParseTableCell(cellEl, isHeader, footnotes, endnotes, options, depth));
        }

        if (cells.Count > 0)
        {
            rows.Add(new TableRowNode(cells, isHeader));
        }
    }

    private static TableCellNode ParseTableCell(
        XElement cellEl,
        bool isHeader,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes,
        ConversionOptions options,
        int depth)
    {
        var cellBlocks = new List<BlockNode>();
        ExtractContainerBlocks(cellEl, cellBlocks, footnotes, endnotes, options, depth + 1);
        var colSpan = ParsePositiveIntAttribute(
            cellEl.Attribute(OpenDocumentMetadataHelper.TableNs + "number-columns-spanned")?.Value,
            1);
        var rowSpan = ParsePositiveIntAttribute(
            cellEl.Attribute(OpenDocumentMetadataHelper.TableNs + "number-rows-spanned")?.Value,
            1);
        return new TableCellNode(cellBlocks, isHeader, colSpan, rowSpan);
    }

    private static int ParsePositiveIntAttribute(string? value, int fallback) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : fallback;

    internal static List<InlineNode> ExtractInlines(
        XElement element,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes)
    {
        var inlines = new List<InlineNode>();
        foreach (var node in element.Nodes())
        {
            ProcessInlineNode(node, inlines, footnotes, endnotes);
        }

        return inlines;
    }

    private static void ProcessInlineNode(
        XNode node,
        List<InlineNode> inlines,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes)
    {
        if (node is XText text)
        {
            AddTextRunIfNonEmpty(text.Value, inlines);
            return;
        }

        if (node is not XElement child)
        {
            return;
        }

        ProcessInlineElement(child, inlines, footnotes, endnotes);
    }

    private static void AddTextRunIfNonEmpty(string value, List<InlineNode> inlines)
    {
        if (value.Length > 0)
        {
            inlines.Add(new TextRunNode(value));
        }
    }

    private static void ProcessInlineElement(
        XElement child,
        List<InlineNode> inlines,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes)
    {
        if (child.Name == OpenDocumentMetadataHelper.TextNs + "span")
        {
            inlines.AddRange(ExtractInlines(child, footnotes, endnotes));
            return;
        }

        if (child.Name == OpenDocumentMetadataHelper.TextNs + "a")
        {
            var href = child.Attribute(OpenDocumentMetadataHelper.XlinkNs + "href")?.Value ?? string.Empty;
            inlines.Add(new LinkNode(href, ExtractInlines(child, footnotes, endnotes)));
            return;
        }

        if (child.Name == OpenDocumentMetadataHelper.TextNs + "line-break")
        {
            inlines.Add(new LineBreakNode(isHard: true));
            return;
        }

        if (child.Name == OpenDocumentMetadataHelper.TextNs + "tab")
        {
            inlines.Add(new TextRunNode("\t"));
            return;
        }

        if (child.Name == OpenDocumentMetadataHelper.TextNs + "s")
        {
            var count = Math.Min(ParsePositiveIntAttribute(child.Attribute(OpenDocumentMetadataHelper.TextNs + "c")?.Value, 1), 128);
            inlines.Add(new TextRunNode(new string(' ', count)));
            return;
        }

        if (child.Name == OpenDocumentMetadataHelper.TextNs + "note")
        {
            ProcessNoteElement(child, footnotes, endnotes);
            return;
        }

        if (child.Name == OpenDocumentMetadataHelper.DrawNs + "frame")
        {
            ProcessDrawFrameInline(child, inlines);
        }
    }

    private static void ProcessNoteElement(
        XElement child,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes)
    {
        var noteClass = child.Attribute(OpenDocumentMetadataHelper.TextNs + "note-class")?.Value;
        var citation = child.Element(OpenDocumentMetadataHelper.TextNs + "note-citation")?.Value ?? "note";
        var body = child.Element(OpenDocumentMetadataHelper.TextNs + "note-body");
        var noteBlocks = CollectNoteParagraphs(body, footnotes, endnotes);

        if (string.Equals(noteClass, "endnote", StringComparison.OrdinalIgnoreCase))
        {
            endnotes.Add(new EndnoteNode(citation, noteBlocks));
            return;
        }

        footnotes.Add(new FootnoteNode(citation, noteBlocks));
    }

    private static List<BlockNode> CollectNoteParagraphs(
        XElement? body,
        List<FootnoteNode> footnotes,
        List<EndnoteNode> endnotes)
    {
        var noteBlocks = new List<BlockNode>();
        if (body is null)
        {
            return noteBlocks;
        }

        foreach (var p in body.Elements(OpenDocumentMetadataHelper.TextNs + "p"))
        {
            noteBlocks.Add(new ParagraphNode(ExtractInlines(p, footnotes, endnotes)));
        }

        return noteBlocks;
    }

    private static void ProcessDrawFrameInline(XElement child, List<InlineNode> inlines)
    {
        var alt = child.Element(OpenDocumentMetadataHelper.SvgNs + "title")?.Value
            ?? child.Element(OpenDocumentMetadataHelper.SvgNs + "desc")?.Value;
        var imgHref = child.Element(OpenDocumentMetadataHelper.DrawNs + "image")?.Attribute(OpenDocumentMetadataHelper.XlinkNs + "href")?.Value ?? string.Empty;
        if (!string.IsNullOrEmpty(imgHref) || !string.IsNullOrEmpty(alt))
        {
            inlines.Add(new ImageNode(imgHref, alt));
        }
    }
}
