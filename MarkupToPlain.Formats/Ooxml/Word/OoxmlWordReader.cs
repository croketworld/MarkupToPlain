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

namespace MarkupToPlain.Formats.Ooxml.Word;

/// <summary>Reads OOXML WordprocessingML (.docx) packages safely without executing macros or active content.</summary>
public sealed class OoxmlWordReader : IFormatReader
{
    internal static readonly XNamespace WNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    internal static readonly XNamespace RNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    internal static readonly XNamespace DcNs = "http://purl.org/dc/elements/1.1/";

    /// <summary>Gets the canonical descriptor for OOXML WordprocessingML (.docx).</summary>
    public static FormatDescriptor DocxDescriptor { get; } = new(
        new FormatIdentifier("docx"),
        "Office Open XML Word (DOCX)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".docx"],
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"],
        "ECMA-376 / ISO/IEC 29500 subset",
        "Extracts headings, paragraphs, formatting runs, hyperlinks, lists, tables, footnotes, endnotes, and core metadata without executing macros.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => DocxDescriptor;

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

        var mainDoc = await ownedPackage
            .ReadEntryXmlAsync("word/document.xml", options, diagList, cancellationToken)
            .ConfigureAwait(false);
        if (mainDoc?.Root is null)
        {
            AddMissingMainDocDiagnosticIfNeeded(diagList);
            return new FormatReadResult(null, diagList, losses);
        }

        var rels = await ReadRelationshipsAsync(ownedPackage, "word/_rels/document.xml.rels", options, diagList, cancellationToken)
            .ConfigureAwait(false);
        var metadata = await ReadCoreMetadataAsync(ownedPackage, DocxDescriptor.Id, options, diagList, cancellationToken)
            .ConfigureAwait(false);
        var footnotes = await ReadNotesAsync(ownedPackage, "word/footnotes.xml", "footnote", rels, options, diagList, cancellationToken)
            .ConfigureAwait(false);
        var endnotes = await ReadNotesAsync(ownedPackage, "word/endnotes.xml", "endnote", rels, options, diagList, cancellationToken)
            .ConfigureAwait(false);

        var body = mainDoc.Root.Element(WNs + "body");
        var blocks = new List<BlockNode>();
        if (body is not null)
        {
            ExtractBodyBlocks(body, blocks, rels);
        }

        var footnoteNodes = footnotes.Select(static pair => new FootnoteNode(pair.Id, pair.Blocks)).ToArray();
        var endnoteNodes = endnotes.Select(static pair => new EndnoteNode(pair.Id, pair.Blocks)).ToArray();
        return new FormatReadResult(new Document(blocks, metadata, footnoteNodes, endnoteNodes), diagList, losses);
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

    private static void AddMissingMainDocDiagnosticIfNeeded(List<Diagnostic> diagnostics)
    {
        if (diagnostics.Any(static d => d.Severity == DiagnosticSeverity.Error))
        {
            return;
        }

        diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, "DOCX package is missing 'word/document.xml'."));
    }

    internal static async Task<Dictionary<string, string>> ReadRelationshipsAsync(
        SafePackageReader package,
        string relsPath,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!package.ContainsEntry(relsPath))
        {
            return map;
        }

        var doc = await package.ReadEntryXmlAsync(relsPath, options, diagnostics, cancellationToken).ConfigureAwait(false);
        if (doc?.Root is null)
        {
            return map;
        }

        foreach (var rel in doc.Root.Elements())
        {
            AddRelationshipIfValid(rel, map);
        }

        return map;
    }

    private static void AddRelationshipIfValid(XElement rel, Dictionary<string, string> map)
    {
        var id = rel.Attribute("Id")?.Value;
        var target = rel.Attribute("Target")?.Value;
        if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(target))
        {
            map[id] = target;
        }
    }

    internal static async Task<DocumentMetadata> ReadCoreMetadataAsync(
        SafePackageReader package,
        FormatIdentifier sourceFormat,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (!package.ContainsEntry("docProps/core.xml"))
        {
            return new DocumentMetadata(sourceFormat: sourceFormat);
        }

        var core = await package.ReadEntryXmlAsync("docProps/core.xml", options, diagnostics, cancellationToken).ConfigureAwait(false);
        if (core?.Root is null)
        {
            return new DocumentMetadata(sourceFormat: sourceFormat);
        }

        var title = core.Root.Element(DcNs + "title")?.Value;
        var author = core.Root.Element(DcNs + "creator")?.Value;
        var lang = core.Root.Element(DcNs + "language")?.Value;
        var desc = core.Root.Element(DcNs + "description")?.Value;

        return new DocumentMetadata(title, author, lang, desc, sourceFormat);
    }

    private static async Task<List<(string Id, List<BlockNode> Blocks)>> ReadNotesAsync(
        SafePackageReader package,
        string path,
        string elementName,
        IReadOnlyDictionary<string, string> rels,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var list = new List<(string, List<BlockNode>)>();
        if (!package.ContainsEntry(path))
        {
            return list;
        }

        var doc = await package.ReadEntryXmlAsync(path, options, diagnostics, cancellationToken).ConfigureAwait(false);
        if (doc?.Root is null)
        {
            return list;
        }

        foreach (var note in doc.Root.Elements(WNs + elementName))
        {
            AddNoteIfNonEmpty(note, rels, list);
        }

        return list;
    }

    private static void AddNoteIfNonEmpty(
        XElement note,
        IReadOnlyDictionary<string, string> rels,
        List<(string Id, List<BlockNode> Blocks)> list)
    {
        var typeAttr = note.Attribute(WNs + "type")?.Value;
        if (typeAttr is "separator" or "continuationSeparator")
        {
            return;
        }

        var id = note.Attribute(WNs + "id")?.Value ?? "note";
        var blocks = new List<BlockNode>();
        foreach (var p in note.Elements(WNs + "p"))
        {
            AddParagraphIfNonEmpty(ExtractParagraphInlines(p, rels), blocks);
        }

        if (blocks.Count > 0)
        {
            list.Add((id, blocks));
        }
    }

    private static void AddParagraphIfNonEmpty(List<InlineNode> inlines, List<BlockNode> blocks)
    {
        if (inlines.Count > 0)
        {
            blocks.Add(new ParagraphNode(inlines));
        }
    }

    private static void ExtractBodyBlocks(
        XElement container,
        List<BlockNode> output,
        IReadOnlyDictionary<string, string> rels)
    {
        var pendingListItems = new List<ListItemNode>();
        foreach (var child in container.Elements())
        {
            ProcessBodyChild(child, pendingListItems, output, rels);
        }

        FlushPendingList(pendingListItems, output);
    }

    private static void ProcessBodyChild(
        XElement child,
        List<ListItemNode> pendingListItems,
        List<BlockNode> output,
        IReadOnlyDictionary<string, string> rels)
    {
        if (child.Name == WNs + "p")
        {
            ProcessWordParagraph(child, pendingListItems, output, rels);
            return;
        }

        if (child.Name == WNs + "tbl")
        {
            FlushPendingList(pendingListItems, output);
            output.Add(ParseTable(child, rels));
        }
    }

    private static void ProcessWordParagraph(
        XElement paragraphEl,
        List<ListItemNode> pendingListItems,
        List<BlockNode> output,
        IReadOnlyDictionary<string, string> rels)
    {
        var pPr = paragraphEl.Element(WNs + "pPr");
        var inlines = ExtractParagraphInlines(paragraphEl, rels);

        if (pPr?.Element(WNs + "numPr") is not null)
        {
            AddPendingListItemIfNonEmpty(inlines, pendingListItems);
            return;
        }

        FlushPendingList(pendingListItems, output);
        if (inlines.Count == 0)
        {
            return;
        }

        var styleVal = pPr?.Element(WNs + "pStyle")?.Attribute(WNs + "val")?.Value;
        output.Add(TryGetHeadingLevel(styleVal, out var level)
            ? new HeadingNode(level, inlines)
            : new ParagraphNode(inlines));
    }

    private static void AddPendingListItemIfNonEmpty(List<InlineNode> inlines, List<ListItemNode> pendingListItems)
    {
        if (inlines.Count > 0)
        {
            pendingListItems.Add(new ListItemNode([new ParagraphNode(inlines)]));
        }
    }

    private static void FlushPendingList(List<ListItemNode> items, List<BlockNode> output)
    {
        if (items.Count > 0)
        {
            output.Add(new ListNode(false, items));
            items.Clear();
        }
    }

    private static bool TryGetHeadingLevel(string? styleName, out int level)
    {
        level = 0;
        if (string.IsNullOrWhiteSpace(styleName))
        {
            return false;
        }

        if (styleName.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(styleName["Heading".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) &&
            parsed is >= 1 and <= 6)
        {
            level = parsed;
            return true;
        }

        if (string.Equals(styleName, "Title", StringComparison.OrdinalIgnoreCase))
        {
            level = 1;
            return true;
        }

        return false;
    }

    private static TableNode ParseTable(XElement tableEl, IReadOnlyDictionary<string, string> rels)
    {
        var rows = new List<TableRowNode>();
        foreach (var tr in tableEl.Elements(WNs + "tr"))
        {
            AddTableRowIfNonEmpty(tr, rows, rels);
        }

        return new TableNode(rows);
    }

    private static void AddTableRowIfNonEmpty(
        XElement tr,
        List<TableRowNode> rows,
        IReadOnlyDictionary<string, string> rels)
    {
        var cells = new List<TableCellNode>();
        foreach (var tc in tr.Elements(WNs + "tc"))
        {
            var cellBlocks = new List<BlockNode>();
            ExtractBodyBlocks(tc, cellBlocks, rels);
            cells.Add(new TableCellNode(cellBlocks));
        }

        if (cells.Count > 0)
        {
            rows.Add(new TableRowNode(cells, isHeader: rows.Count == 0));
        }
    }

    private static List<InlineNode> ExtractParagraphInlines(XElement p, IReadOnlyDictionary<string, string> rels)
    {
        var inlines = new List<InlineNode>();
        foreach (var child in p.Elements())
        {
            ProcessParagraphInlineChild(child, inlines, rels);
        }

        return inlines;
    }

    private static void ProcessParagraphInlineChild(
        XElement child,
        List<InlineNode> inlines,
        IReadOnlyDictionary<string, string> rels)
    {
        if (child.Name == WNs + "r")
        {
            AppendRunInlines(child, inlines);
            return;
        }

        if (child.Name == WNs + "hyperlink")
        {
            AppendHyperlinkInlines(child, inlines, rels);
        }
    }

    private static void AppendHyperlinkInlines(
        XElement hyperlink,
        List<InlineNode> inlines,
        IReadOnlyDictionary<string, string> rels)
    {
        var relId = hyperlink.Attribute(RNs + "id")?.Value;
        var target = relId is not null && rels.TryGetValue(relId, out var resolved) ? resolved : string.Empty;
        var linkInlines = new List<InlineNode>();
        foreach (var run in hyperlink.Elements(WNs + "r"))
        {
            AppendRunInlines(run, linkInlines);
        }

        inlines.Add(new LinkNode(target, linkInlines));
    }

    private static void AppendRunInlines(XElement run, List<InlineNode> inlines)
    {
        var rPr = run.Element(WNs + "rPr");
        var isBold = rPr?.Element(WNs + "b") is not null;
        var isItalic = rPr?.Element(WNs + "i") is not null;

        foreach (var part in run.Elements())
        {
            AppendRunPart(part, isBold, isItalic, inlines);
        }
    }

    private static void AppendRunPart(XElement part, bool isBold, bool isItalic, List<InlineNode> inlines)
    {
        if (part.Name == WNs + "t")
        {
            AppendFormattedTextRun(part.Value, isBold, isItalic, inlines);
            return;
        }

        if (part.Name == WNs + "tab")
        {
            inlines.Add(new TextRunNode("\t"));
            return;
        }

        if (part.Name == WNs + "br")
        {
            inlines.Add(new LineBreakNode(isHard: true));
        }
    }

    private static void AppendFormattedTextRun(string text, bool isBold, bool isItalic, List<InlineNode> inlines)
    {
        if (text.Length == 0)
        {
            return;
        }

        InlineNode node = new TextRunNode(text);
        if (isBold)
        {
            node = new StrongNode([node]);
        }
        else if (isItalic)
        {
            node = new EmphasisNode([node]);
        }

        inlines.Add(node);
    }
}
