using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using System.Xml.Linq;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Ooxml.Presentation;

/// <summary>Reads the shapes of a slide in document order.</summary>
internal sealed class SlideParser(IReadOnlyDictionary<string, OoxmlRelationship> relationships, IReadOnlyDictionary<string, XElement> diagrams)
{
    private readonly List<BlockNode> _output = [];

    public int Charts { get; private set; }

    public List<BlockNode> Read(XElement slide, bool onlyBody = false)
    {
        var tree = slide.Descendants().FirstOrDefault(static e => e.Name.LocalName == "spTree");
        if (tree is not null)
        {
            ReadShapes(tree, onlyBody);
        }

        return _output;
    }

    private static XElement? Child(XElement? element, string name) => element?.Elements().FirstOrDefault(e => e.Name.LocalName == name);

    private static XElement? Descendant(XElement element, string name) => element.Descendants().FirstOrDefault(e => e.Name.LocalName == name);

    private static string? Id(XElement? element, string name) => element?.Attributes().FirstOrDefault(a => a.Name.LocalName == name && a.Name.Namespace != XNamespace.None)?.Value;

    private void ReadShapes(XElement tree, bool onlyBody)
    {
        foreach (var element in tree.Elements())
        {
            switch (element.Name.LocalName)
            {
                case "sp":
                    ReadShape(element, onlyBody);
                    break;
                case "grpSp":
                    ReadShapes(element, onlyBody);
                    break;
                case "AlternateContent" when element.Elements().FirstOrDefault() is { } choice:
                    ReadShapes(choice, onlyBody);
                    break;
                case "graphicFrame" when !onlyBody:
                    ReadFrame(element);
                    break;
                case "pic" when !onlyBody:
                    ReadPicture(element);
                    break;
            }
        }
    }

    private void ReadShape(XElement shape, bool onlyBody)
    {
        var placeholder = Descendant(shape, "ph");
        var type = placeholder?.Attribute("type")?.Value;
        if (type is "sldNum" or "dt" or "ftr" or "hdr" or "sldImg" || (onlyBody && type != "body"))
        {
            return;
        }

        var body = Child(shape, "txBody");
        if (body is null)
        {
            return;
        }

        if (type is "title" or "ctrTitle")
        {
            AddTitle(body);
            return;
        }

        // The main text area of a slide shows bullets unless the paragraph turns them off.
        var hasBullets = !onlyBody && placeholder is not null && type is null or "body" or "obj";
        ReadText(body, hasBullets && placeholder is not null && !onlyBody, _output);
    }

    private void AddTitle(XElement body)
    {
        var inlines = new List<InlineNode>();
        foreach (var paragraph in body.Elements().Where(static e => e.Name.LocalName == "p"))
        {
            var line = ReadParagraph(paragraph, ignoreStyle: true);
            if (line.Count > 0 && inlines.Count > 0)
            {
                inlines.Add(new TextRunNode(" "));
            }

            inlines.AddRange(line);
        }

        if (inlines.Count > 0)
        {
            _output.Add(new HeadingNode(1, inlines));
        }
    }

    private void ReadText(XElement body, bool hasBullets, List<BlockNode> output)
    {
        var lists = new ListTreeBuilder();
        foreach (var paragraph in body.Elements().Where(static e => e.Name.LocalName == "p"))
        {
            var inlines = ReadParagraph(paragraph, ignoreStyle: false);
            if (inlines.Count == 0)
            {
                continue;
            }

            var properties = Child(paragraph, "pPr");
            var level = int.TryParse(properties?.Attribute("lvl")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            var numbering = Child(properties, "buAutoNum");
            var isItem = numbering is not null || Child(properties, "buChar") is not null || Child(properties, "buBlip") is not null ||
                (hasBullets && Child(properties, "buNone") is null);
            if (!isItem)
            {
                lists.Flush(output);
                output.Add(CodeParagraph.TryCreate(inlines) is { } code ? code : new ParagraphNode(inlines));
                continue;
            }

            var start = int.TryParse(numbering?.Attribute("startAt")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var first) ? first : 1;
            lists.Add(level + 1, numbering is not null, [new ParagraphNode(inlines)], start: start);
        }

        lists.Flush(output);
    }

    private List<InlineNode> ReadParagraph(XElement paragraph, bool ignoreStyle)
    {
        var builder = new StyledTextBuilder();
        foreach (var element in paragraph.Elements())
        {
            ReadInline(element, builder, ignoreStyle);
        }

        var inlines = builder.Build();
        return inlines.All(static i => i is LineBreakNode || (i is TextRunNode text && string.IsNullOrWhiteSpace(text.Text))) ? [] : inlines;
    }

    private void ReadInline(XElement element, StyledTextBuilder builder, bool ignoreStyle)
    {
        switch (element.Name.LocalName)
        {
            case "r" or "fld":
                var properties = Child(element, "rPr");
                var link = Id(Child(properties, "hlinkClick"), "id") is { } id && relationships.TryGetValue(id, out var relationship) && relationship.IsExternal
                    ? relationship.Target : null;
                var text = (Child(element, "t")?.Value ?? string.Empty).Replace('\v', ' ');
                var baseline = int.TryParse(properties?.Attribute("baseline")?.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var shift) ? shift : 0;
                var isCode = Child(properties, "latin")?.Attribute("typeface")?.Value is { } font && (font.StartsWith("Courier", StringComparison.Ordinal) || font == "Consolas");
                builder.Add(
                    baseline == 0 ? text : ScriptText.Convert(text, baseline > 0),
                    new RunStyle(!ignoreStyle && IsOn(properties, "b"), !ignoreStyle && IsOn(properties, "i"), !ignoreStyle && isCode, link));
                break;
            case "br":
                builder.Add(ignoreStyle ? new TextRunNode(" ") : new LineBreakNode(isHard: true));
                break;
            case "m" or "oMath" or "oMathPara":
                builder.Add(new InlineMathNode(string.Concat(element.Elements().Select(OfficeMath.Linearize)).Trim()));
                break;
            case "AlternateContent" when element.Elements().FirstOrDefault() is { } choice:
                foreach (var child in choice.Elements())
                {
                    ReadInline(child, builder, ignoreStyle);
                }

                break;
        }
    }

    private static bool IsOn(XElement? properties, string name) => properties?.Attribute(name)?.Value is "1" or "true";

    private void ReadFrame(XElement frame)
    {
        if (Descendant(frame, "tbl") is { } table)
        {
            AddTable(table);
        }
        else if (Id(Descendant(frame, "relIds"), "dm") is { } id && diagrams.TryGetValue(id, out var diagram))
        {
            foreach (var point in diagram.Descendants().Where(static e => e.Name.LocalName == "t" && e.Parent?.Name.LocalName == "pt"))
            {
                ReadText(point, hasBullets: false, _output);
            }
        }
        else if (Descendant(frame, "chart") is not null)
        {
            Charts++;
        }
    }

    private void AddTable(XElement table)
    {
        var rows = new List<TableRowNode>();
        var hasHeader = Child(table, "tblPr")?.Attribute("firstRow")?.Value is "1" or "true";
        foreach (var row in table.Elements().Where(static e => e.Name.LocalName == "tr"))
        {
            var isHeader = hasHeader && rows.Count == 0;
            var cells = row.Elements().Where(static e => e.Name.LocalName == "tc").Select(cell => ReadCell(cell, isHeader)).ToArray();
            rows.Add(new TableRowNode(cells, isHeader));
        }

        _output.Add(new TableNode(rows));
    }

    private TableCellNode ReadCell(XElement cell, bool isHeader)
    {
        var blocks = new List<BlockNode>();
        if (Child(cell, "txBody") is { } body)
        {
            ReadText(body, hasBullets: false, blocks);
        }

        return new TableCellNode(blocks, isHeader);
    }

    private void ReadPicture(XElement picture)
    {
        var description = Descendant(picture, "cNvPr")?.Attribute("descr")?.Value;
        if (string.IsNullOrWhiteSpace(description))
        {
            return;
        }

        var id = Id(Descendant(picture, "blip"), "embed");
        _output.Add(new ParagraphNode([new ImageNode(id is not null && relationships.TryGetValue(id, out var image) ? image.Target : "image", description.Trim())]));
    }
}