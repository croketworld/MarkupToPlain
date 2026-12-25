using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Common;

/// <summary>The part shared by the writers of light markup: how blocks and lines are put together.</summary>
internal abstract class MarkupRenderer(Document document, ConversionOptions options)
{
    private Dictionary<BlockNode, int>? _levels;

    protected Document Source => document;

    protected ConversionOptions Options => options;

    protected DocumentNotes Notes { get; } = new(document, options);

    /// <summary>Gets the blocks of the document without the sections, whose titles become headings.</summary>
    protected IReadOnlyList<BlockNode> Content { get; } = Flatten(DocumentContent.GetBlocks(document));

    public abstract string Render();

    protected string Blocks(IReadOnlyList<BlockNode> blocks, string separator = "\n\n")
    {
        var output = new StringBuilder();
        BlockNode? previous = null;
        foreach (var block in Flatten(blocks))
        {
            var text = Block(block);
            if (text.Length == 0)
            {
                continue;
            }

            output.Append(previous is null ? string.Empty : Separator(previous, block) ?? separator).Append(text);
            previous = block;
        }

        return output.ToString();
    }

    protected string Inlines(IReadOnlyList<InlineNode> inlines) => string.Concat(DocumentContent.JoinRuns(inlines).Select(Inline));

    /// <summary>Puts a mark before the first line and the same space before the others.</summary>
    protected static string Hang(string mark, string text) => mark + text.Replace("\n", "\n" + new string(' ', mark.Length), StringComparison.Ordinal).TrimBlankLines();

    protected static string Prefix(string prefix, string text) => string.Join('\n', text.Split('\n').Select(line => (prefix + line).TrimEnd()));

    protected virtual string? Separator(BlockNode previous, BlockNode next) => null;

    protected abstract string Heading(int level, string text);

    /// <summary>Gets a value indicating whether the format rejects skipped levels and headings inside other blocks.</summary>
    protected virtual bool HasOutline => false;

    private Dictionary<BlockNode, int> Outline => _levels ??= BuildOutline(Content);

    private static Dictionary<BlockNode, int> BuildOutline(IReadOnlyList<BlockNode> blocks)
    {
        var outline = new Dictionary<BlockNode, int>(ReferenceEqualityComparer.Instance);
        var open = new Stack<int>();
        foreach (var heading in blocks.OfType<HeadingNode>())
        {
            while (open.TryPeek(out var level) && level >= heading.Level)
            {
                open.Pop();
            }

            open.Push(heading.Level);
            outline[heading] = open.Count;
        }

        return outline;
    }

    protected abstract string Paragraph(string text);

    protected abstract string Quote(string text);

    protected abstract string Code(CodeBlockNode code);

    protected abstract string Rule();

    protected abstract string List(ListNode list);

    protected abstract string Table(TableNode table);

    protected abstract string Escape(string text);

    protected abstract string NoteReference(DocumentNotes.Note note);

    protected abstract string Strong(StrongNode strong);

    protected abstract string Emphasis(EmphasisNode emphasis);

    protected abstract string CodeSpan(string code);

    protected abstract string Link(string target, string text);

    protected abstract string Image(ImageNode image);

    protected abstract string Formula(string expression);

    protected abstract string LineBreak();

    protected string Inline(InlineNode inline) =>
        inline switch
        {
            TextRunNode text => string.Concat(Notes.Split(text.Text).Select(p => p.Note is null ? Escape(p.Text) : NoteReference(p.Note))),
            StrongNode strong => strong.Inlines.Count == 0 ? string.Empty : Strong(strong),
            EmphasisNode emphasis => emphasis.Inlines.Count == 0 ? string.Empty : Emphasis(emphasis),
            CodeSpanNode code => code.Code.Length == 0 ? string.Empty : CodeSpan(code.Code),
            LinkNode link => Link(link.Target, Inlines(link.Inlines)),
            ImageNode image => Image(image),
            InlineMathNode math => Formula(math.Expression),
            LineBreakNode { IsHard: true } => LineBreak(),
            LineBreakNode => " ",
            _ => string.Empty
        };

    private string Block(BlockNode block) =>
        block switch
        {
            HeadingNode heading when HasOutline && !Outline.ContainsKey(heading) => Paragraph(Inlines([new StrongNode(heading.Inlines)]).ReplaceLineEndings(" ")),
            HeadingNode heading when HasOutline => Heading(Outline[heading], Inlines(heading.Inlines).ReplaceLineEndings(" ").Trim()),
            HeadingNode heading => Heading(heading.Level, Inlines(heading.Inlines).ReplaceLineEndings(" ").Trim()),
            ParagraphNode paragraph => Paragraph(Inlines(paragraph.Inlines).Trim()),
            BlockQuoteNode quote => Quote(Blocks(quote.Children)),
            CodeBlockNode code => Code(code),
            ThematicBreakNode => Rule(),
            ListNode list => list.Items.Count == 0 ? string.Empty : List(list),
            TableNode table => table.Rows.Count == 0 ? string.Empty : Table(table),
            UnknownNode unknown => Code(new CodeBlockNode(unknown.RawText)),
            _ => string.Empty
        };

    private static List<BlockNode> Flatten(IReadOnlyList<BlockNode> blocks)
    {
        var output = new List<BlockNode>(blocks.Count);
        foreach (var block in blocks)
        {
            if (block is not SectionNode section)
            {
                output.Add(block);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(section.Title))
            {
                output.Add(new HeadingNode(2, [new TextRunNode(section.Title)]));
            }

            output.AddRange(Flatten(section.Children));
        }

        return output;
    }
}

/// <summary>Small helpers for text made of lines.</summary>
internal static class MarkupLines
{
    /// <summary>Removes the spaces of lines that have nothing else.</summary>
    public static string TrimBlankLines(this string text) =>
        string.Join('\n', text.Split('\n').Select(static line => string.IsNullOrWhiteSpace(line) ? string.Empty : line));
}