using System;
using System.Collections.Generic;
using System.Globalization;
using AngleSharp.Dom;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Html;

public sealed partial class HtmlFormatReader
{
    private static void ExtractBlocks(
        INode container,
        List<BlockNode> output,
        ConversionOptions options,
        int depth)
    {
        if (depth > options.MaxDepth)
        {
            return;
        }

        var inlineBuffer = new List<InlineNode>();
        foreach (var child in container.ChildNodes)
        {
            ProcessChildNode(child, inlineBuffer, output, options, depth);
        }

        FlushInlineBuffer(inlineBuffer, output);
    }

    private static void ProcessChildNode(
        INode child,
        List<InlineNode> inlineBuffer,
        List<BlockNode> output,
        ConversionOptions options,
        int depth)
    {
        if (child is IText textNode)
        {
            AppendTextIfNotBlank(textNode.Data, inlineBuffer);
            return;
        }

        if (child is not IElement element || ShouldSkipElement(element, options))
        {
            return;
        }

        var tag = element.TagName.ToUpperInvariant();
        if (IsBlockTag(tag))
        {
            FlushInlineBuffer(inlineBuffer, output);
            AddBlockElement(element, tag, output, options, depth + 1);
            return;
        }

        ExtractInline(element, inlineBuffer, options, depth + 1);
    }

    private static void AppendTextIfNotBlank(string text, List<InlineNode> inlineBuffer)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            inlineBuffer.Add(new TextRunNode(text));
        }
    }

    private static void AddBlockElement(
        IElement element,
        string tag,
        List<BlockNode> output,
        ConversionOptions options,
        int depth)
    {
        if (tag is "H1" or "H2" or "H3" or "H4" or "H5" or "H6")
        {
            var level = int.Parse(tag[1..], CultureInfo.InvariantCulture);
            output.Add(new HeadingNode(level, CollectInlinesFromChildren(element, options, depth), element.Id));
            return;
        }

        if (tag == "P")
        {
            AddParagraphIfNonEmpty(element, output, options, depth);
            return;
        }

        if (tag == "BLOCKQUOTE")
        {
            var quoteChildren = new List<BlockNode>();
            ExtractBlocks(element, quoteChildren, options, depth);
            output.Add(new BlockQuoteNode(quoteChildren, element.Id));
            return;
        }

        if (tag == "PRE")
        {
            var codeChild = element.QuerySelector("code");
            output.Add(new CodeBlockNode(element.TextContent, ExtractCodeLanguage(codeChild ?? element), element.Id));
            return;
        }

        if (tag == "HR")
        {
            output.Add(new ThematicBreakNode(element.Id));
            return;
        }

        if (tag is "UL" or "OL")
        {
            AddListElement(element, tag == "OL", output, options, depth);
            return;
        }

        if (tag == "TABLE")
        {
            output.Add(ParseTable(element, options, depth));
            return;
        }

        if (tag is "SECTION" or "ARTICLE" or "MAIN")
        {
            AddSectionIfNonEmpty(element, output, options, depth);
            return;
        }

        ExtractBlocks(element, output, options, depth);
    }

    private static void AddParagraphIfNonEmpty(
        IElement element,
        List<BlockNode> output,
        ConversionOptions options,
        int depth)
    {
        var pInlines = CollectInlinesFromChildren(element, options, depth);
        if (pInlines.Count > 0)
        {
            output.Add(new ParagraphNode(pInlines, element.Id));
        }
    }

    private static void AddListElement(
        IElement element,
        bool isOrdered,
        List<BlockNode> output,
        ConversionOptions options,
        int depth)
    {
        var start = isOrdered ? ParseListStart(element.GetAttribute("start")) : 1;
        var listItems = new List<ListItemNode>();
        foreach (var child in element.Children)
        {
            AddListItemIfMatched(child, listItems, options, depth);
        }

        output.Add(new ListNode(isOrdered, listItems, start, element.Id));
    }

    private static int ParseListStart(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0
            ? parsed
            : 1;

    private static void AddListItemIfMatched(
        IElement child,
        List<ListItemNode> listItems,
        ConversionOptions options,
        int depth)
    {
        if (!string.Equals(child.TagName, "LI", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var itemBlocks = new List<BlockNode>();
        ExtractBlocks(child, itemBlocks, options, depth + 1);
        listItems.Add(new ListItemNode(itemBlocks, id: child.Id));
    }

    private static void AddSectionIfNonEmpty(
        IElement element,
        List<BlockNode> output,
        ConversionOptions options,
        int depth)
    {
        var sectionBlocks = new List<BlockNode>();
        ExtractBlocks(element, sectionBlocks, options, depth);
        if (sectionBlocks.Count > 0)
        {
            output.Add(new SectionNode(sectionBlocks, element.GetAttribute("aria-label"), element.Id));
        }
    }

    private static bool ShouldSkipElement(IElement element, ConversionOptions options)
    {
        var tag = element.TagName.ToUpperInvariant();
        if (tag is "SCRIPT" or "STYLE" or "NOSCRIPT" or "TEMPLATE")
        {
            return true;
        }

        if (options.IncludeHiddenContent)
        {
            return false;
        }

        return element.HasAttribute("hidden") ||
               string.Equals(element.GetAttribute("aria-hidden"), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBlockTag(string tag) =>
        tag is "H1" or "H2" or "H3" or "H4" or "H5" or "H6"
            or "P" or "DIV" or "BLOCKQUOTE" or "PRE" or "HR"
            or "UL" or "OL" or "TABLE" or "SECTION" or "ARTICLE"
            or "HEADER" or "FOOTER" or "NAV" or "ASIDE" or "MAIN" or "FIGURE";

    private static string? ExtractCodeLanguage(IElement element)
    {
        var classAttr = element.GetAttribute("class");
        if (string.IsNullOrWhiteSpace(classAttr))
        {
            return null;
        }

        var parts = classAttr.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var i = 0;
        while (i < parts.Length && !parts[i].StartsWith("language-", StringComparison.OrdinalIgnoreCase))
        {
            i++;
        }

        return i < parts.Length ? parts[i]["language-".Length..] : null;
    }
}
