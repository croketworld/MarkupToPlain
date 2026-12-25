using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AngleSharp.Dom;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Formats.Common;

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
            inlineBuffer.Add(new TextRunNode(textNode.Data));
            return;
        }

        if (child is not IElement element || ShouldSkipElement(element, options))
        {
            return;
        }

        var tag = element.TagName.ToUpperInvariant();
        if (IsBlockTag(tag) || HoldsBlocks(element, tag))
        {
            FlushInlineBuffer(inlineBuffer, output);
            AddBlockElement(element, tag, output, options, depth + 1);
            return;
        }

        ExtractInline(element, inlineBuffer, options, depth + 1);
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
            output.Add(new HeadingNode(level, InlineWhitespace.Collapse(CollectInlinesFromChildren(element, options, depth)), element.Id));
            return;
        }

        if (tag == "DT")
        {
            var term = InlineWhitespace.Collapse(CollectInlinesFromChildren(element, options, depth));
            output.Add(new ParagraphNode([new StrongNode(term)], element.Id));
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
            output.Add(new CodeBlockNode(element.TextContent.Trim('\n', '\r'), ExtractCodeLanguage(codeChild ?? element), element.Id));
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
        var pInlines = InlineWhitespace.Collapse(CollectInlinesFromChildren(element, options, depth));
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
        var checkbox = child.QuerySelector("input[type=checkbox]");
        var isOwn = checkbox is not null && ReferenceEquals(checkbox.Closest("li"), child);
        listItems.Add(new ListItemNode(itemBlocks, isOwn ? checkbox!.HasAttribute("checked") : null, child.Id));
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
        if (tag is "SCRIPT" or "STYLE" or "NOSCRIPT" or "TEMPLATE" or "IFRAME" or "OBJECT" or "SELECT" or "TEXTAREA")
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
            or "HEADER" or "FOOTER" or "NAV" or "ASIDE" or "MAIN" or "FIGURE"
            or "FIGCAPTION" or "DL" or "DT" or "DD" or "ADDRESS" or "DETAILS" or "SUMMARY"
            or "FORM" or "FIELDSET" or "LEGEND" or "CENTER" or "HGROUP" or "MENU" or "SEARCH" or "DIALOG";

    /// <summary>Links and unknown elements can wrap whole blocks; then they are read as containers.</summary>
    private static bool HoldsBlocks(IElement element, string tag) =>
        tag is not ("MATH" or "SVG") && element.QuerySelector("p,div,h1,h2,h3,h4,h5,h6,ul,ol,table,pre,blockquote,section,article,figure") is not null;

    private static string? ExtractCodeLanguage(IElement element)
    {
        var names = string.Concat(element.ClassName, " ", element.ParentElement?.LocalName == "pre" ? element.ParentElement.ClassName : string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var name in names)
        {
            foreach (var prefix in (ReadOnlySpan<string>)["language-", "lang-", "highlight-source-"])
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && name.Length > prefix.Length)
                {
                    return name[prefix.Length..];
                }
            }
        }

        // Pandoc writes class="sourceCode python".
        return names.Contains("sourceCode") ? names.FirstOrDefault(static n => n != "sourceCode") : null;
    }
}
