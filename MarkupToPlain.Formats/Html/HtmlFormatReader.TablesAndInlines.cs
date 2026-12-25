using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Xhtml;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Html;

public sealed partial class HtmlFormatReader
{
    private static TableNode ParseTable(IElement tableElement, ConversionOptions options, int depth)
    {
        var caption = tableElement.Children.FirstOrDefault(static c => c.LocalName == "caption")?.TextContent.Trim();
        var rows = new List<TableRowNode>();

        foreach (var tr in tableElement.QuerySelectorAll("tr").Where(row => ReferenceEquals(row.Closest("table"), tableElement)))
        {
            ParseTableRow(tr, rows, options, depth);
        }

        return new TableNode(rows, caption, tableElement.Id);
    }

    private static void ParseTableRow(
        IElement tr,
        List<TableRowNode> rows,
        ConversionOptions options,
        int depth)
    {
        var isHeaderRow = tr.ParentElement is not null &&
                          string.Equals(tr.ParentElement.TagName, "THEAD", StringComparison.OrdinalIgnoreCase);

        var cells = new List<TableCellNode>();
        foreach (var cellEl in tr.Children)
        {
            ParseTableCell(cellEl, isHeaderRow, cells, options, depth);
        }

        if (cells.Count > 0)
        {
            rows.Add(new TableRowNode(cells, isHeaderRow || cells.All(static c => c.IsHeader)));
        }
    }

    private static void ParseTableCell(
        IElement cellEl,
        bool isHeaderRow,
        List<TableCellNode> cells,
        ConversionOptions options,
        int depth)
    {
        var cellTag = cellEl.TagName.ToUpperInvariant();
        if (cellTag is not ("TH" or "TD"))
        {
            return;
        }

        var isHeader = isHeaderRow || cellTag == "TH";
        var colSpan = ParsePositiveInt(cellEl.GetAttribute("colspan"), 1);
        var rowSpan = ParsePositiveInt(cellEl.GetAttribute("rowspan"), 1);
        var cellBlocks = new List<BlockNode>();
        ExtractBlocks(cellEl, cellBlocks, options, depth + 1);
        cells.Add(new TableCellNode(cellBlocks, isHeader, colSpan, rowSpan));
    }

    private static int ParsePositiveInt(string? value, int fallback) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : fallback;

    private static List<InlineNode> CollectInlinesFromChildren(IElement element, ConversionOptions options, int depth)
    {
        var inlines = new List<InlineNode>();
        foreach (var child in element.ChildNodes)
        {
            CollectSingleInlineChild(child, inlines, options, depth);
        }

        return inlines;
    }

    private static void CollectSingleInlineChild(
        INode child,
        List<InlineNode> inlines,
        ConversionOptions options,
        int depth)
    {
        if (child is IText textNode)
        {
            inlines.Add(new TextRunNode(textNode.Data));
            return;
        }

        if (child is IElement childEl && !ShouldSkipElement(childEl, options))
        {
            ExtractInline(childEl, inlines, options, depth + 1);
        }
    }

    private static void ExtractInline(
        IElement element,
        List<InlineNode> output,
        ConversionOptions options,
        int depth)
    {
        if (depth > options.MaxDepth)
        {
            return;
        }

        var tag = element.TagName.ToUpperInvariant();
        if (tag == "BR")
        {
            output.Add(new LineBreakNode(isHard: true));
            return;
        }

        if (tag is "EM" or "I")
        {
            output.Add(new EmphasisNode(CollectInlinesFromChildren(element, options, depth)));
            return;
        }

        if (tag is "STRONG" or "B")
        {
            output.Add(new StrongNode(CollectInlinesFromChildren(element, options, depth)));
            return;
        }

        if (tag is "CODE" or "SAMP" or "KBD")
        {
            output.Add(new CodeSpanNode(element.TextContent));
            return;
        }

        if (tag == "MATH")
        {
            output.Add(new InlineMathNode(ReadMath(element)));
            return;
        }

        if (tag == "Q")
        {
            output.Add(new TextRunNode("“"));
            output.AddRange(CollectInlinesFromChildren(element, options, depth));
            output.Add(new TextRunNode("”"));
            return;
        }

        if (tag is "SUP" or "SUB" && element.ChildElementCount == 0)
        {
            output.Add(new TextRunNode(ScriptText.Convert(element.TextContent, tag == "SUP")));
            return;
        }

        if (tag is "INPUT" or "WBR")
        {
            return;
        }

        if (tag == "A" && element.HasAttribute("href"))
        {
            var href = element.GetAttribute("href") ?? string.Empty;
            output.Add(new LinkNode(href, CollectInlinesFromChildren(element, options, depth), element.GetAttribute("title")));
            return;
        }

        if (tag == "IMG")
        {
            var src = element.GetAttribute("src") ?? string.Empty;
            output.Add(new ImageNode(src, element.GetAttribute("alt"), element.GetAttribute("title")));
            return;
        }

        foreach (var child in element.ChildNodes)
        {
            CollectSingleInlineChild(child, output, options, depth);
        }
    }

    private static string ReadMath(IElement element)
    {
        if (element.QuerySelector("annotation[encoding='application/x-tex']") is { } source)
        {
            return source.TextContent.Trim();
        }

        try
        {
            return MathMlText.Read(XElement.Parse(element.ToHtml(XhtmlMarkupFormatter.Instance)));
        }
        catch (XmlException)
        {
            return element.TextContent.Trim();
        }
    }

    private static void FlushInlineBuffer(List<InlineNode> buffer, List<BlockNode> output)
    {
        if (buffer.Count == 0)
        {
            return;
        }

        var inlines = InlineWhitespace.Collapse(buffer);
        if (ContainsNonWhitespace(inlines))
        {
            output.Add(new ParagraphNode(inlines));
        }

        buffer.Clear();
    }

    private static bool ContainsNonWhitespace(List<InlineNode> buffer) =>
        buffer.Any(static item => item is not TextRunNode text || !string.IsNullOrWhiteSpace(text.Text));
}
