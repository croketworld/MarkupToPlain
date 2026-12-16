using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Markdig;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;
using CoreDocument = MarkupToPlain.Core.Documents.Document;
using MdBlock = Markdig.Syntax.Block;
using MdInline = Markdig.Syntax.Inlines.Inline;
using MdTable = Markdig.Extensions.Tables.Table;
using MdTableCell = Markdig.Extensions.Tables.TableCell;
using MdTableRow = Markdig.Extensions.Tables.TableRow;

namespace MarkupToPlain.Formats.Markdown;

/// <summary>Reads CommonMark and GitHub Flavored Markdown into the intermediate document model using Markdig.</summary>
public sealed class MarkdownFormatReader : IFormatReader
{
    private readonly FormatDescriptor _descriptor;
    private readonly MarkdownPipeline _pipeline;

    /// <summary>Gets the canonical descriptor for Markdown (CommonMark / GFM).</summary>
    public static FormatDescriptor MarkdownDescriptor { get; } = new(
        new FormatIdentifier("markdown"),
        "Markdown (CommonMark / GFM)",
        FormatStatus.Stable,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".md", ".markdown"],
        ["text/markdown"],
        "CommonMark + GFM tables/tasklists/footnotes",
        "Parsed with Markdig AST without executing embedded HTML.");

    /// <summary>Initializes a new <see cref="MarkdownFormatReader"/>.</summary>
    public MarkdownFormatReader(FormatDescriptor? descriptor = null)
    {
        _descriptor = descriptor ?? MarkdownDescriptor;
        _pipeline = new MarkdownPipelineBuilder()
            .UsePipeTables()
            .UseTaskLists()
            .UseFootnotes()
            .Build();
    }

    /// <inheritdoc />
    public FormatDescriptor Descriptor => _descriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var markdown = await FormatInputTextReader.ReadTextAsync(input, options, cancellationToken).ConfigureAwait(false);
        var mdDoc = Markdig.Markdown.Parse(markdown, _pipeline);

        var blocks = new List<BlockNode>();
        var footnotes = new List<FootnoteNode>();

        for (var i = 0; i < mdDoc.Count; i++)
        {
            ProcessTopLevelBlock(mdDoc[i], blocks, footnotes);
        }

        var doc = new CoreDocument(
            blocks,
            new DocumentMetadata(sourceFormat: _descriptor.Id),
            footnotes);
        return new FormatReadResult(doc);
    }

    private static void ProcessTopLevelBlock(MdBlock block, List<BlockNode> blocks, List<FootnoteNode> footnotes)
    {
        if (block is FootnoteGroup group)
        {
            ConvertFootnotes(group, footnotes);
            return;
        }

        if (ConvertBlock(block) is BlockNode converted)
        {
            blocks.Add(converted);
        }
    }

    private static void ConvertFootnotes(FootnoteGroup group, List<FootnoteNode> output)
    {
        for (var i = 0; i < group.Count; i++)
        {
            ConvertSingleFootnote(group[i], i + 1, output);
        }
    }

    private static void ConvertSingleFootnote(MdBlock block, int fallbackOrder, List<FootnoteNode> output)
    {
        if (block is not Footnote footnote)
        {
            return;
        }

        var label = footnote.Label ?? (footnote.Order > 0
            ? footnote.Order.ToString(CultureInfo.InvariantCulture)
            : fallbackOrder.ToString(CultureInfo.InvariantCulture));
        var childBlocks = ConvertContainer(footnote);
        output.Add(new FootnoteNode(label, childBlocks));
    }

    private static BlockNode? ConvertBlock(MdBlock block) =>
        block switch
        {
            HeadingBlock heading => new HeadingNode(Math.Clamp(heading.Level, 1, 6), ConvertInlines(heading.Inline)),
            ParagraphBlock paragraph => new ParagraphNode(ConvertInlines(paragraph.Inline)),
            QuoteBlock quote => new BlockQuoteNode(ConvertContainer(quote)),
            FencedCodeBlock fenced => new CodeBlockNode(ExtractLeafLines(fenced), fenced.Info),
            CodeBlock code => new CodeBlockNode(ExtractLeafLines(code)),
            ThematicBreakBlock => new ThematicBreakNode(),
            ListBlock list => ConvertList(list),
            MdTable table => ConvertTable(table),
            HtmlBlock html => new UnknownNode("markdown", "html-block", ExtractLeafLines(html)),
            _ => null
        };

    private static List<BlockNode> ConvertContainer(ContainerBlock container)
    {
        var result = new List<BlockNode>(container.Count);
        for (var i = 0; i < container.Count; i++)
        {
            AddConvertedBlockIfAny(container[i], result);
        }

        return result;
    }

    private static void AddConvertedBlockIfAny(MdBlock block, List<BlockNode> output)
    {
        if (ConvertBlock(block) is BlockNode converted)
        {
            output.Add(converted);
        }
    }

    private static ListNode ConvertList(ListBlock list)
    {
        var items = new List<ListItemNode>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            AddListItemIfValid(list[i], items);
        }

        var start = int.TryParse(list.OrderedStart, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 1;
        return new ListNode(list.IsOrdered, items, start);
    }

    private static void AddListItemIfValid(MdBlock block, List<ListItemNode> items)
    {
        if (block is not ListItemBlock itemBlock)
        {
            return;
        }

        bool? isChecked = null;
        var childBlocks = new List<BlockNode>();
        for (var c = 0; c < itemBlock.Count; c++)
        {
            ProcessListItemChild(itemBlock[c], childBlocks, ref isChecked);
        }

        items.Add(new ListItemNode(childBlocks, isChecked));
    }

    private static void ProcessListItemChild(MdBlock child, List<BlockNode> childBlocks, ref bool? isChecked)
    {
        if (child is ParagraphBlock p && p.Inline?.FirstChild is TaskList task)
        {
            isChecked = task.Checked;
        }

        AddConvertedBlockIfAny(child, childBlocks);
    }

    private static TableNode ConvertTable(MdTable table)
    {
        var rows = new List<TableRowNode>(table.Count);
        for (var r = 0; r < table.Count; r++)
        {
            AddTableRowIfValid(table[r], rows);
        }

        return new TableNode(rows);
    }

    private static void AddTableRowIfValid(MdBlock block, List<TableRowNode> rows)
    {
        if (block is not MdTableRow row)
        {
            return;
        }

        var cells = new List<TableCellNode>(row.Count);
        for (var c = 0; c < row.Count; c++)
        {
            AddTableCellIfValid(row[c], row.IsHeader, cells);
        }

        rows.Add(new TableRowNode(cells, row.IsHeader));
    }

    private static void AddTableCellIfValid(MdBlock block, bool isHeader, List<TableCellNode> cells)
    {
        if (block is not MdTableCell cell)
        {
            return;
        }

        cells.Add(new TableCellNode(ConvertContainer(cell), isHeader));
    }

    private static List<InlineNode> ConvertInlines(ContainerInline? container)
    {
        var result = new List<InlineNode>();
        if (container is null)
        {
            return result;
        }

        for (MdInline? current = container.FirstChild; current is not null; current = current.NextSibling)
        {
            ConvertInlineNode(current, result);
        }

        return result;
    }

    private static void ConvertInlineNode(MdInline current, List<InlineNode> result)
    {
        if (current is TaskList)
        {
            return;
        }

        if (current is LiteralInline literal)
        {
            result.Add(new TextRunNode(literal.Content.ToString()));
            return;
        }

        if (current is EmphasisInline emphasis)
        {
            var children = ConvertInlines(emphasis);
            result.Add(emphasis.DelimiterCount >= 2 ? new StrongNode(children) : new EmphasisNode(children));
            return;
        }

        if (current is CodeInline code)
        {
            result.Add(new CodeSpanNode(code.Content));
            return;
        }

        if (current is LinkInline link)
        {
            result.Add(ConvertLinkInline(link));
            return;
        }

        if (current is LineBreakInline lineBreak)
        {
            result.Add(new LineBreakNode(lineBreak.IsHard));
            return;
        }

        if (current is FootnoteLink footnoteLink)
        {
            var label = footnoteLink.Footnote.Label ?? footnoteLink.Index.ToString(CultureInfo.InvariantCulture);
            result.Add(new TextRunNode(string.Concat("[^", label, "]")));
            return;
        }

        if (current is ContainerInline nested)
        {
            result.AddRange(ConvertInlines(nested));
        }
    }

    private static InlineNode ConvertLinkInline(LinkInline link)
    {
        if (link.IsImage)
        {
            var alt = ExtractLinkAltText(link);
            return new ImageNode(link.Url ?? string.Empty, alt, link.Title);
        }

        return new LinkNode(link.Url ?? string.Empty, ConvertInlines(link), link.Title);
    }

    private static string ExtractLinkAltText(LinkInline link)
    {
        var sb = new StringBuilder();
        for (MdInline? child = link.FirstChild; child is not null; child = child.NextSibling)
        {
            AppendLiteralInline(sb, child);
        }

        return sb.ToString();
    }

    private static void AppendLiteralInline(StringBuilder sb, MdInline inline)
    {
        if (inline is LiteralInline lit)
        {
            sb.Append(lit.Content.ToString());
        }
    }

    private static string ExtractLeafLines(LeafBlock leaf)
    {
        var sb = new StringBuilder();
        var lines = leaf.Lines;
        for (var i = 0; i < lines.Count; i++)
        {
            AppendLeafLine(sb, lines.Lines[i].Slice.ToString(), i > 0);
        }

        return sb.ToString();
    }

    private static void AppendLeafLine(StringBuilder sb, string line, bool prependNewLine)
    {
        if (prependNewLine)
        {
            sb.Append('\n');
        }

        sb.Append(line);
    }
}
