using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Common;

/// <summary>Gives any document as data, and nested data as a flat list of names and values.</summary>
internal static class StructuredData
{
    private const string RootListName = "item";

    /// <summary>Returns the data of the document or, if it is a text, a description of its content.</summary>
    public static StructuredValue Get(Document document) => document.StructuredData ?? Describe(document);

    /// <summary>Returns every simple value with the path that leads to it, such as <c>server.ports[0]</c>.</summary>
    public static IEnumerable<KeyValuePair<string, StructuredValue>> Flatten(string path, StructuredValue value) =>
        value.Kind switch
        {
            StructuredValueKind.Mapping when value.ObjectEntries.Count > 0 =>
                value.ObjectEntries.SelectMany(e => Flatten(path.Length == 0 ? e.Key : $"{path}.{e.Key}", e.Value)),
            StructuredValueKind.Array when value.ArrayItems.Count > 0 =>
                value.ArrayItems.SelectMany((item, index) => Flatten($"{(path.Length == 0 ? RootListName : path)}[{index.ToString(CultureInfo.InvariantCulture)}]", item)),
            _ => [new KeyValuePair<string, StructuredValue>(path.Length == 0 ? "value" : path, value)]
        };

    /// <summary>Reports what a text loses when it is written as data.</summary>
    public static IEnumerable<LossItem> EstimateTextLoss(Document document)
    {
        var count = document.StructuredData is null ? document.Blocks.Sum(CountFormatting) : 0;
        return count == 0 ? EstimateXmlLoss(document) : [new LossItem("InlineFormatting", "Data files do not keep bold or italic text.", count)];
    }

    /// <summary>Reports what XML data loses when it is written as a text.</summary>
    public static IEnumerable<LossItem> EstimateDataLoss(Document document)
    {
        var count = Elements(document).Sum(static e => e.Attributes().Count(static a => !a.IsNamespaceDeclaration));
        return count == 0 ? [] : [new LossItem("XmlAttributes", "Texts do not keep the attributes of the elements.", count)];
    }

    private static IEnumerable<LossItem> EstimateXmlLoss(Document document)
    {
        var namespaces = Elements(document).SelectMany(static e => e.Attributes()).Count(static a => a.IsNamespaceDeclaration);
        if (namespaces > 0)
        {
            yield return new LossItem("XmlNamespaces", "Data files do not keep the namespaces of the names.", namespaces);
        }

        var mixed = Elements(document).Count(static e => e.HasElements && e.Nodes().OfType<XText>().Any(static t => !string.IsNullOrWhiteSpace(t.Value)));
        if (mixed > 0)
        {
            yield return new LossItem("MixedContent", "Data files do not keep the order of texts and elements that are mixed.", mixed);
        }
    }

    private static IEnumerable<XElement> Elements(Document document) => (document.Source as XDocument)?.Descendants() ?? [];

    private static int CountFormatting(DocumentNode node) =>
        (node is StrongNode or EmphasisNode ? 1 : 0) + node.EnumerateChildren().Sum(CountFormatting);

    private static StructuredValue Describe(Document document)
    {
        var entries = new List<KeyValuePair<string, StructuredValue>>
        {
            Entry("metadata", StructuredValue.FromObject(
                new[] { ("title", document.Metadata.Title), ("author", document.Metadata.Author), ("language", document.Metadata.Language) }
                    .Where(static m => !string.IsNullOrWhiteSpace(m.Item2))
                    .Select(static m => Entry(m.Item1, m.Item2!)))),
            Entry("blocks", Describe(document.Blocks))
        };
        AddNotes(entries, "footnotes", document.Footnotes.Select(static n => (n.Label, n.Blocks)));
        AddNotes(entries, "endnotes", document.Endnotes.Select(static n => (n.Label, n.Blocks)));
        return StructuredValue.FromObject(entries);
    }

    private static void AddNotes(List<KeyValuePair<string, StructuredValue>> entries, string name, IEnumerable<(string Label, IReadOnlyList<BlockNode> Blocks)> notes)
    {
        var items = notes.Select(static n => StructuredValue.FromObject([Entry("label", n.Label), Entry("blocks", Describe(n.Blocks))])).ToArray();
        if (items.Length > 0)
        {
            entries.Add(Entry(name, StructuredValue.FromArray(items)));
        }
    }

    private static StructuredValue Describe(IReadOnlyList<BlockNode> blocks) => StructuredValue.FromArray(blocks.Select(Describe));

    private static StructuredValue Describe(BlockNode block)
    {
        var entries = new List<KeyValuePair<string, StructuredValue>>();
        switch (block)
        {
            case HeadingNode heading:
                entries.AddRange([Entry("type", "heading"), Entry("level", Number(heading.Level))]);
                AddText(entries, heading.Inlines);
                break;
            case ParagraphNode paragraph:
                entries.Add(Entry("type", "paragraph"));
                AddText(entries, paragraph.Inlines);
                break;
            case CodeBlockNode code:
                entries.Add(Entry("type", "code"));
                if (code.Language is not null)
                {
                    entries.Add(Entry("language", code.Language));
                }

                entries.Add(Entry("code", code.Code));
                break;
            case ListNode list:
                AddList(entries, list);
                break;
            case TableNode table:
                AddTable(entries, table);
                break;
            case SectionNode section:
                entries.Add(Entry("type", "section"));
                if (section.Title is not null)
                {
                    entries.Add(Entry("title", section.Title));
                }

                entries.Add(Entry("children", Describe(section.Children)));
                break;
            case BlockQuoteNode quote:
                entries.AddRange([Entry("type", "blockquote"), Entry("children", Describe(quote.Children))]);
                break;
            case UnknownNode unknown:
                entries.AddRange([Entry("type", "raw"), Entry("format", unknown.OriginFormat), Entry("text", unknown.RawText)]);
                break;
            default:
                entries.Add(Entry("type", "break"));
                break;
        }

        return StructuredValue.FromObject(entries);
    }

    private static void AddList(List<KeyValuePair<string, StructuredValue>> entries, ListNode list)
    {
        entries.AddRange([Entry("type", "list"), Entry("ordered", StructuredValue.FromBoolean(list.IsOrdered))]);
        if (list.IsOrdered && list.StartNumber != 1)
        {
            entries.Add(Entry("start", Number(list.StartNumber)));
        }

        entries.Add(Entry("items", StructuredValue.FromArray(list.Items.Select(static i => Describe(i.Children)))));
        if (list.Items.Any(static i => i.IsChecked is not null))
        {
            entries.Add(Entry("checked", StructuredValue.FromArray(list.Items.Select(static i => i.IsChecked is { } value ? StructuredValue.FromBoolean(value) : StructuredValue.Null))));
        }
    }

    private static void AddTable(List<KeyValuePair<string, StructuredValue>> entries, TableNode table)
    {
        entries.Add(Entry("type", "table"));
        if (!string.IsNullOrWhiteSpace(table.Caption))
        {
            entries.Add(Entry("caption", table.Caption));
        }

        entries.Add(Entry("headerRows", Number(table.Rows.TakeWhile(static r => r.IsHeader || (r.Cells.Count > 0 && r.Cells.All(static c => c.IsHeader))).Count())));
        entries.Add(Entry("rows", StructuredValue.FromArray(DocumentContent.ToGrid(table).Select(static row =>
            StructuredValue.FromArray(row.Select(static cell => Describe(cell?.Blocks ?? [])))))));
    }

    private static void AddText(List<KeyValuePair<string, StructuredValue>> entries, IReadOnlyList<InlineNode> inlines)
    {
        entries.Add(Entry("text", Text(inlines)));
        var all = inlines.SelectMany(Descend).ToArray();
        AddItems("links", all.OfType<LinkNode>().Select(static l => StructuredValue.FromObject([Entry("text", Text(l.Inlines)), Entry("url", l.Target)])));
        AddItems("images", all.OfType<ImageNode>().Select(static i => StructuredValue.FromObject([Entry("text", i.AlternativeText ?? string.Empty), Entry("source", i.Source)])));

        void AddItems(string name, IEnumerable<StructuredValue> items)
        {
            var values = items.ToArray();
            if (values.Length > 0)
            {
                entries.Add(Entry(name, StructuredValue.FromArray(values)));
            }
        }
    }

    private static IEnumerable<InlineNode> Descend(InlineNode inline) =>
        inline.EnumerateChildren().OfType<InlineNode>().SelectMany(Descend).Prepend(inline);

    private static string Text(IReadOnlyList<InlineNode> inlines) =>
        string.Concat(inlines.Select(static inline => inline switch
        {
            TextRunNode text => text.Text,
            CodeSpanNode code => code.Code,
            InlineMathNode math => math.Expression,
            ImageNode image => image.AlternativeText ?? string.Empty,
            LineBreakNode lineBreak => lineBreak.IsHard ? "\n" : " ",
            _ => Text([.. inline.EnumerateChildren().OfType<InlineNode>()])
        }));

    private static StructuredValue Number(int value) => StructuredValue.FromNumber(value.ToString(CultureInfo.InvariantCulture));

    private static KeyValuePair<string, StructuredValue> Entry(string key, string value) => new(key, StructuredValue.FromString(value));

    private static KeyValuePair<string, StructuredValue> Entry(string key, StructuredValue value) => new(key, value);
}