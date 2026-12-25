using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AngleSharp.Dom;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;

namespace MarkupToPlain.Formats.Html;

/// <summary>Finds the notes of a page and leaves "[^label]" where each one is called.</summary>
internal static class HtmlNotes
{
    private const string ReferenceSelector = "a[role=doc-noteref],a.footnote-ref,a[data-footnote-ref],a[epub\\:type=noteref]";
    private const string BacklinkSelector = "a[role=doc-backlink],a.footnote-back,a.footnote-backref,a[data-footnote-backref]";
    private const string ContainerSelector = "section.footnotes,div.footnotes,section[data-footnotes],[role=doc-endnotes],[role=doc-footnotes]";

    public static List<FootnoteNode> Extract(IDocument dom, Func<IElement, List<BlockNode>> read, HashSet<string> usedLabels)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        var notes = new List<FootnoteNode>();
        var definitions = new List<IElement>();
        foreach (var reference in dom.QuerySelectorAll(ReferenceSelector).ToList())
        {
            var target = reference.GetAttribute("href") ?? string.Empty;
            var definition = target.StartsWith('#', StringComparison.Ordinal) ? dom.GetElementById(Uri.UnescapeDataString(target[1..])) : null;
            if (definition is null)
            {
                continue;
            }

            if (!labels.TryGetValue(target, out var label))
            {
                label = CreateLabel(reference, usedLabels);
                labels[target] = label;
                RemoveBacklinks(definition);
                notes.Add(new FootnoteNode(label, read(definition)));
                definitions.Add(definition);
            }

            reference.Replace(dom.CreateTextNode(string.Concat("[^", label, "]")));
        }

        RemoveDefinitions(dom, definitions);
        return notes;
    }

    private static string CreateLabel(IElement reference, HashSet<string> usedLabels)
    {
        var label = reference.TextContent.Trim().Trim('[', ']', '(', ')');
        var number = usedLabels.Count + 1;
        while (label.Length is 0 or > 20 || !usedLabels.Add(label))
        {
            label = number.ToString(CultureInfo.InvariantCulture);
            number++;
        }

        return label;
    }
    private static void RemoveBacklinks(IElement definition)
    {
        foreach (var backlink in definition.QuerySelectorAll(BacklinkSelector).ToList())
        {
            if (backlink.NextSibling is IText after && string.IsNullOrWhiteSpace(backlink.PreviousSibling?.TextContent))
            {
                after.Data = after.Data.TrimStart('.', ')', ':', ' ', '\u00A0');
            }

            backlink.Remove();
        }
    }

    private static void RemoveDefinitions(IDocument dom, List<IElement> definitions)
    {
        foreach (var definition in definitions)
        {
            definition.Remove();
        }

        foreach (var container in dom.QuerySelectorAll(ContainerSelector).ToList())
        {
            if (container.QuerySelector("li,p,dd") is null)
            {
                container.Remove();
            }
        }
    }
}