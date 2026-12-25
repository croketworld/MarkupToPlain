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

namespace MarkupToPlain.Formats.Xml.Vocabularies;

/// <summary>Reads DocBook, JATS, TEI, and DITA, whose elements share most of their meaning under different names.</summary>
internal sealed class XmlVocabularyParser
{
    private readonly LineMarkupContext _context;
    private readonly XElement _root;
    private readonly bool _isTei;
    private readonly Dictionary<string, string> _noteLabels = new(StringComparer.Ordinal);

    public XmlVocabularyParser(LineMarkupContext context, XElement root)
    {
        _context = context;
        _root = root;
        _isTei = Name(root).StartsWith("TEI", StringComparison.Ordinal);
        var referenced = root.Descendants().Where(IsNoteReference).Select(static e => e.Attribute("rid")!.Value).Distinct(StringComparer.Ordinal);
        foreach (var id in referenced)
        {
            _noteLabels[id] = (_noteLabels.Count + 1).ToString(CultureInfo.InvariantCulture);
        }
    }

    public List<BlockNode> Parse()
    {
        ReadHeader();
        var flow = new FlowBuilder();
        if (_context.Title is not null)
        {
            flow.AddBlock(new HeadingNode(1, [new TextRunNode(_context.Title)]));
        }

        if (_context.Author is not null)
        {
            flow.AddBlock(new ParagraphNode([new TextRunNode(_context.Author)]));
        }

        ReadBlock(_root, flow, 0);
        return flow.Finish();
    }

    private static string Name(XElement element) => element.Name.LocalName.ToUpperInvariant();

    private static string? Attribute(XElement element, string name) =>
        element.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;

    private static string Clean(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool IsNoteReference(XElement element) =>
        Name(element) == "XREF" && element.Attribute("ref-type")?.Value is "fn" or "table-fn" && element.Attribute("rid") is not null;

    private static bool IsHeader(XElement element) =>
        Name(element) is "INFO" or "ARTICLEINFO" or "BOOKINFO" or "FRONT" or "TEIHEADER" or "PROLOG";

    private void ReadHeader()
    {
        var header = _root.Elements().FirstOrDefault(IsHeader);
        var title = _root.Elements().FirstOrDefault(static e => Name(e) is "TITLE") ??
            header?.Descendants().FirstOrDefault(static e => Name(e) is "TITLE" or "ARTICLE-TITLE");
        _context.Title = title is null || Clean(title.Value).Length == 0 ? null : Clean(title.Value);
        _context.Language = Attribute(_root, "lang");
        if (header is null)
        {
            return;
        }

        var authors = header.Descendants()
            .Where(static e => Name(e) is "AUTHOR" || (Name(e) is "CONTRIB" && e.Attribute("contrib-type")?.Value is null or "author"))
            .Select(ReadPerson).Where(static a => a.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        _context.Author = authors.Count == 0 ? null : string.Join(", ", authors);
    }

    private static string ReadPerson(XElement person)
    {
        var parts = person.Descendants().Where(static e => !e.HasElements && Name(e) is "FIRSTNAME" or "GIVEN-NAMES" or "FORENAME" or "OTHERNAME").ToList();
        parts.AddRange(person.Descendants().Where(static e => Name(e) is "SURNAME"));
        var full = parts.Count > 0
            ? string.Join(' ', parts.Select(static p => p.Value))
            : (person.Descendants().FirstOrDefault(static e => Name(e) is "PERSONNAME" or "STRING-NAME" or "NAME" or "PERSNAME") ?? person).Value;
        return Clean(full);
    }

    private void ReadChildren(XElement element, FlowBuilder flow, int level, bool inline)
    {
        if (!_context.CanNest)
        {
            flow.Append(element.Value);
            return;
        }

        _context.Depth++;
        foreach (var node in element.Nodes())
        {
            if (node is XText text)
            {
                flow.Append(text.Value);
            }
            else if (node is XElement child && !(inline && ReadInline(child, flow, level)))
            {
                ReadBlock(child, flow, level);
            }
        }

        _context.Depth--;
    }

    private List<BlockNode> Blocks(XElement element, int level)
    {
        var flow = new FlowBuilder();
        ReadChildren(element, flow, level, inline: true);
        return flow.Finish();
    }

    private List<InlineNode> Inlines(XElement element)
    {
        var flow = new FlowBuilder();
        ReadChildren(element, flow, 1, inline: true);
        return flow.FinishInline();
    }

    private void ReadBlock(XElement element, FlowBuilder flow, int level)
    {
        switch (Name(element))
        {
            case "INFO" or "ARTICLEINFO" or "BOOKINFO" or "FRONT" or "TEIHEADER" or "PROLOG" or "SECTIONINFO" or "CHAPTERINFO":
                ReadInfo(element, flow, level);
                break;
            case "METADATA" or "JOURNAL-META" or "PERMISSIONS" or "INDEXTERM" or "COLSPEC" or "REMARK" or "DRAFT-COMMENT" or "OBJECT-ID" or "RELATED-LINKS":
                break;
            case "TITLE" or "HEAD" or "ARTICLE-TITLE":
                ReadTitle(element, flow, level);
                break;
            case "SECTION" or "SECT1" or "SECT2" or "SECT3" or "SECT4" or "SECT5" or "SIMPLESECT" or "CHAPTER" or "APPENDIX" or "PART" or "PREFACE" or "GLOSSARY"
                or "BIBLIOGRAPHY" or "SEC" or "REF-LIST" or "ACK" or "APP" or "DIV" or "DIV1" or "DIV2" or "DIV3" or "DIV4" or "TOPIC" or "CONCEPT" or "TASK" or "REFERENCE"
                or "EXAMPLE" when element != _root:
                flow.FlushParagraph();
                ReadChildren(element, flow, level + 1, inline: false);
                flow.FlushParagraph();
                break;
            case "P" or "PARA" or "SIMPARA" or "SHORTDESC" or "CMD" or "INFO-P" or "L" or "SUBTITLE":
                ReadParagraph(element, flow, level);
                break;
            case "AB":
                ReadAnonymousBlock(element, flow, level);
                break;
            case "PROGRAMLISTING" or "SCREEN" or "LITERALLAYOUT" or "CODEBLOCK" or "PREFORMAT" or "EG" or "MSGBLOCK" or "PRE" or "SYNOPSIS" or "CODE" or "EGXML":
                flow.AddBlock(new CodeBlockNode(element.Value.Trim('\n', '\r'), Attribute(element, "language") ?? Attribute(element, "lang")));
                break;
            case "BLOCKQUOTE" or "DISP-QUOTE" or "LQ" or "QUOTE" or "CIT" or "EPIGRAPH":
                flow.AddBlock(new BlockQuoteNode(Blocks(element, level)));
                break;
            default:
                ReadOtherBlock(element, flow, level);
                break;
        }
    }

    private void ReadOtherBlock(XElement element, FlowBuilder flow, int level)
    {
        switch (Name(element))
        {
            case "ITEMIZEDLIST" or "ORDEREDLIST" or "UL" or "OL" or "SL" or "LIST" or "STEPS" or "STEPS-UNORDERED" or "SUBSTEPS" or "PROCEDURE" or "SIMPLELIST" or "CHOICES":
                AddList(element, flow, level);
                break;
            case "VARLISTENTRY" or "DEF-ITEM" or "DLENTRY" or "GLOSSENTRY":
                AddDefinition(element, flow, level);
                break;
            case "TABLE" or "INFORMALTABLE" or "SIMPLETABLE" or "PROPERTIES" or "CHOICETABLE":
                AddTable(element, flow, level);
                break;
            case "TABLE-WRAP":
                AddTableWrap(element, flow, level);
                break;
            case "FN" or "FOOTNOTE":
                AddNote(element, flow, level);
                break;
            case "MILESTONE":
                flow.AddBlock(new ThematicBreakNode());
                break;
            case "TOPICREF" or "CHAPTERREF" when element.HasAttributes:
                AddTopicReferences(element, flow);
                break;
            default:
                flow.FlushParagraph();
                ReadUnknownBlock(element, flow, level);
                flow.FlushParagraph();
                break;
        }
    }

    private void ReadUnknownBlock(XElement element, FlowBuilder flow, int level)
    {
        if (!ReadInline(element, flow, level))
        {
            var hasText = element.Nodes().OfType<XText>().Any(static t => !string.IsNullOrWhiteSpace(t.Value));
            ReadChildren(element, flow, level, hasText);
        }
    }

    /// <summary>Title and authors are already read at the start; of the rest only the summary is text for the reader.</summary>
    private void ReadInfo(XElement element, FlowBuilder flow, int level)
    {
        if (element.Parent != _root && element.Elements().FirstOrDefault(static e => Name(e) is "TITLE") is { } title)
        {
            ReadTitle(title, flow, level);
        }

        foreach (var summary in element.Descendants().Where(static e => Name(e) is "ABSTRACT" or "LEGALNOTICE"))
        {
            ReadChildren(summary, flow, level + 1, inline: false);
            flow.FlushParagraph();
        }
    }

    private void ReadTitle(XElement element, FlowBuilder flow, int level)
    {
        var parent = element.Parent;
        if (parent == _root && _context.Title is not null)
        {
            return;
        }

        var inlines = Inlines(element);
        if (inlines.Count == 0)
        {
            return;
        }

        if (parent is not null && Name(parent) is "FIGURE" or "FIG" or "FORMALPARA" or "EQUATION" or "LIST" or "ITEMIZEDLIST" or "ORDEREDLIST" or "NOTE" or "TIP" or "WARNING"
            or "CAUTION" or "IMPORTANT" or "SIDEBAR" or "CAPTION" or "VARIABLELIST" or "PROCEDURE" or "LG")
        {
            flow.AddBlock(new ParagraphNode([new StrongNode(inlines)]));
            return;
        }

        flow.AddBlock(new HeadingNode(Math.Clamp(level + (_context.Title is null ? 0 : 1), 1, 6), inlines));
    }

    private void ReadParagraph(XElement element, FlowBuilder flow, int level)
    {
        flow.FlushParagraph();
        ReadChildren(element, flow, level, inline: true);
        flow.FlushParagraph();
    }

    private void ReadAnonymousBlock(XElement element, FlowBuilder flow, int level)
    {
        if (Attribute(element, "type")?.Contains("code", StringComparison.OrdinalIgnoreCase) == true)
        {
            flow.AddBlock(new CodeBlockNode(element.Value.Trim('\n', '\r')));
            return;
        }

        ReadParagraph(element, flow, level);
    }

    private void AddList(XElement element, FlowBuilder flow, int level)
    {
        var kind = Attribute(element, "list-type") ?? Attribute(element, "type") ?? string.Empty;
        if (kind == "gloss" || element.Elements().Any(static e => Name(e) == "LABEL"))
        {
            AddLabeledList(element, flow, level);
            return;
        }

        var ordered = Name(element) is "ORDEREDLIST" or "OL" or "STEPS" or "SUBSTEPS" or "PROCEDURE" ||
            kind.StartsWith("order", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("alpha", StringComparison.OrdinalIgnoreCase) ||
            kind.StartsWith("roman", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("number", StringComparison.OrdinalIgnoreCase);
        foreach (var title in element.Elements().Where(static e => Name(e) is "TITLE" or "HEAD"))
        {
            ReadTitle(title, flow, level);
        }

        var items = element.Elements()
            .Where(static e => Name(e) is "LISTITEM" or "LI" or "SLI" or "LIST-ITEM" or "ITEM" or "STEP" or "SUBSTEP" or "MEMBER" or "CHOICE")
            .Select(item => new ListItemNode(Blocks(item, level))).ToArray();
        var start = int.TryParse(Attribute(element, "startingnumber"), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;
        if (items.Length > 0)
        {
            flow.AddBlock(new ListNode(ordered, items, start));
        }
    }

    private void AddLabeledList(XElement element, FlowBuilder flow, int level)
    {
        foreach (var child in element.Elements())
        {
            if (Name(child) == "LABEL")
            {
                flow.AddBlock(new ParagraphNode([new StrongNode(Inlines(child))]));
            }
            else
            {
                ReadParagraph(child, flow, level);
            }
        }
    }

    private void AddDefinition(XElement element, FlowBuilder flow, int level)
    {
        foreach (var child in element.Elements())
        {
            if (Name(child) is "TERM" or "DT" or "GLOSSTERM")
            {
                flow.AddBlock(new ParagraphNode([new StrongNode(Inlines(child))]));
            }
            else
            {
                ReadParagraph(child, flow, level);
            }
        }
    }

    private void AddTableWrap(XElement element, FlowBuilder flow, int level)
    {
        foreach (var caption in element.Elements().Where(static e => Name(e) == "CAPTION"))
        {
            ReadParagraph(caption, flow, level);
        }

        foreach (var other in element.Elements().Where(static e => Name(e) is not ("CAPTION" or "LABEL")))
        {
            ReadBlock(other, flow, level);
        }
    }

    private void AddTable(XElement element, FlowBuilder flow, int level)
    {
        var caption = element.Elements().FirstOrDefault(static e => Name(e) is "TITLE" or "CAPTION" or "HEAD");
        var rows = new List<TableRowNode>();
        foreach (var row in element.Descendants().Where(static e => Name(e) is "ROW" or "TR" or "STROW" or "STHEAD" or "PROPERTY" or "PROPHEAD" or "CHROW" or "CHHEAD"))
        {
            var isHeader = Name(row) is "STHEAD" or "PROPHEAD" or "CHHEAD" || Name(row.Parent!) == "THEAD" || Attribute(row, "role") == "label";
            var cells = row.Elements().Select(cell => new TableCellNode(Blocks(cell, level), isHeader || Name(cell) == "TH", ReadSpan(cell))).ToArray();
            if (cells.Length > 0)
            {
                rows.Add(new TableRowNode(cells, isHeader || cells.All(static c => c.IsHeader)));
            }
        }

        if (rows.Count > 0)
        {
            flow.AddBlock(new TableNode(rows, caption is null ? null : Clean(caption.Value)));
        }
    }

    private static int ReadSpan(XElement cell) =>
        int.TryParse(Attribute(cell, "colspan") ?? Attribute(cell, "cols"), NumberStyles.None, CultureInfo.InvariantCulture, out var span) ? Math.Max(1, span) : 1;

    private void AddNote(XElement element, FlowBuilder flow, int level)
    {
        var content = new XElement(element);
        content.Elements().Where(static e => Name(e) == "LABEL").Remove();
        var blocks = Blocks(content, level);
        if (Attribute(element, "id") is { } id && _noteLabels.TryGetValue(id, out var label))
        {
            _context.DefineNote(label, blocks);
            return;
        }

        flow.Append(_context.AddInlineNote(blocks));
    }

    private static void AddTopicReferences(XElement element, FlowBuilder flow)
    {
        flow.AddBlock(new ListNode(false, [CreateTopicItem(element)]));
    }

    private static ListItemNode CreateTopicItem(XElement element)
    {
        var target = Attribute(element, "href") ?? string.Empty;
        var label = Attribute(element, "navtitle") ?? element.Descendants().FirstOrDefault(static e => Name(e) == "NAVTITLE")?.Value ?? target;
        List<BlockNode> blocks = [new ParagraphNode([target.Length > 0 ? new LinkNode(target, [new TextRunNode(Clean(label))]) : new TextRunNode(Clean(label))])];
        var nested = element.Elements().Where(static e => Name(e) == "TOPICREF").Select(CreateTopicItem).ToArray();
        if (nested.Length > 0)
        {
            blocks.Add(new ListNode(false, nested));
        }

        return new ListItemNode(blocks);
    }

    /// <summary>Reads an element that is part of the running text. Returns false when it is a block.</summary>
    private bool ReadInline(XElement element, FlowBuilder flow, int level)
    {
        switch (Name(element))
        {
            case "EMPHASIS" or "HI":
                var style = string.Concat(Attribute(element, "role"), Attribute(element, "rend"), Attribute(element, "rendition"));
                AppendStyled(element, style, flow);
                return true;
            case "BOLD" or "B" or "STRONG" or "UICONTROL":
                flow.Append(new StrongNode(Inlines(element)));
                return true;
            case "ITALIC" or "I" or "EM" or "EMPH" or "FOREIGN" or "CITETITLE":
                flow.Append(new EmphasisNode(Inlines(element)));
                return true;
            case "LITERAL" or "MONOSPACE" or "CODEPH" or "TT" or "COMMAND" or "FILENAME" or "FILEPATH" or "CMDNAME" or "USERINPUT" or "VARNAME" or "FUNCTION" or "OPTION":
            case "CODE" when element.Parent is not null && !IsStructural(element.Parent):
                flow.Append(new CodeSpanNode(element.Value));
                return true;
            case "LINK" or "ULINK" or "EXT-LINK" or "URI" or "XREF" or "REF" or "PTR" or "EMAIL":
                AppendLink(element, flow);
                return true;
            case "FOOTNOTE":
                AddNote(element, flow, level);
                return true;
            case "FN" when element.Parent is not null && Name(element.Parent) != "FN-GROUP":
                AddNote(element, flow, level);
                return true;
            case "NOTE" when _isTei:
                AddNote(element, flow, level);
                return true;
            default:
                return ReadInlineObject(element, flow);
        }
    }

    private static bool IsStructural(XElement parent) => Name(parent) is "SEC" or "BODY" or "DIV" or "SECTION" or "FIG" or "BOXED-TEXT" or "DISP-QUOTE";

    private void AppendStyled(XElement element, string style, FlowBuilder flow)
    {
        if (style.Contains("bold", StringComparison.OrdinalIgnoreCase) || style.Contains("strong", StringComparison.OrdinalIgnoreCase))
        {
            flow.Append(new StrongNode(Inlines(element)));
        }
        else if (style.Contains("code", StringComparison.OrdinalIgnoreCase) || style.Contains("mono", StringComparison.OrdinalIgnoreCase))
        {
            flow.Append(new CodeSpanNode(element.Value));
        }
        else
        {
            flow.Append(new EmphasisNode(Inlines(element)));
        }
    }

    private bool ReadInlineObject(XElement element, FlowBuilder flow)
    {
        switch (Name(element))
        {
            case "GRAPHIC" or "INLINE-GRAPHIC" or "IMAGE" or "IMAGEDATA":
                AppendImage(element, flow);
                return true;
            case "TEXTOBJECT" or "ALT" or "FIGDESC":
                return true;
            case "MATH" or "TEX-MATH" or "MATHPHRASE" or "FORMULA":
                AppendMath(element, flow);
                return true;
            case "ALTERNATIVES":
                var formula = element.Elements().FirstOrDefault(static e => Name(e) == "TEX-MATH") ?? element.Elements().FirstOrDefault();
                return formula is null || ReadInlineObject(formula, flow);
            case "QUOTE" when !_isTei:
            case "Q":
                flow.Append('“');
                ReadChildren(element, flow, 1, inline: true);
                flow.Append('”');
                return true;
            case "LB" or "BREAK":
                flow.Append(new LineBreakNode(isHard: true));
                return true;
            case "SUP" or "SUB" or "SUPERSCRIPT" or "SUBSCRIPT" when !element.HasElements:
                flow.Append(ScriptText.Convert(element.Value, Name(element).StartsWith("SUP", StringComparison.Ordinal)));
                return true;
            case "SUP" or "SUB" or "SUPERSCRIPT" or "SUBSCRIPT" or "PHRASE" or "PH" or "SEG" or "KEYWORD" or "TERM" or "ACRONYM" or "ABBREV" or "NAME" or "PERSNAME" or "PLACENAME"
                or "DATE" or "TITLE" or "INLINE-FORMULA" or "INLINEEQUATION" or "INLINEMEDIAOBJECT" or "NAMED-CONTENT" or "STYLED-CONTENT" or "SC" or "UNDERLINE" or "U" or "TM" or "ORGNAME":
                ReadChildren(element, flow, 1, inline: true);
                return true;
            default:
                return false;
        }
    }

    private void AppendLink(XElement element, FlowBuilder flow)
    {
        if (IsNoteReference(element) && _noteLabels.TryGetValue(element.Attribute("rid")!.Value, out var note))
        {
            flow.Append(_context.ReferenceNote(note));
            return;
        }

        var label = Inlines(element);
        var target = Attribute(element, "href") ?? Attribute(element, "url") ?? Attribute(element, "target") ??
            (Name(element) == "EMAIL" ? "mailto:" + element.Value.Trim() : Name(element) == "URI" ? element.Value.Trim() : string.Empty);
        if (target.Length == 0)
        {
            var reference = Attribute(element, "linkend") ?? Attribute(element, "rid");
            foreach (var inline in label.Count > 0 || reference is null ? label : [new TextRunNode(string.Concat("[", reference, "]"))])
            {
                flow.Append(inline);
            }

            return;
        }

        flow.Append(new LinkNode(target, label.Count > 0 ? label : [new TextRunNode(target)]));
    }

    private static void AppendImage(XElement element, FlowBuilder flow)
    {
        var source = Attribute(element, "fileref") ?? Attribute(element, "href") ?? Attribute(element, "url") ?? string.Empty;
        var holder = element.Ancestors().FirstOrDefault(static e => Name(e) is "MEDIAOBJECT" or "INLINEMEDIAOBJECT" or "FIGURE" or "FIG") ?? element;
        var alternative = Attribute(element, "alt") ??
            holder.Descendants().FirstOrDefault(static e => Name(e) is "TEXTOBJECT" or "ALT" or "ALT-TEXT" or "FIGDESC")?.Value;
        flow.Append(new ImageNode(source, alternative is null ? null : Clean(alternative)));
    }

    private static void AppendMath(XElement element, FlowBuilder flow) =>
        flow.Append(new InlineMathNode(Name(element) == "MATH" ? MathMlText.Read(element) : Clean(element.Value).Trim('$')));
}