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
namespace MarkupToPlain.Formats.Common;

/// <summary>Base for markup languages that are read line by line: paragraphs, indented lists and inline marks.</summary>
internal abstract class LineMarkupParser
{
    private readonly List<string> _paragraph = [];

    protected LineMarkupParser(LineMarkupContext context, IReadOnlyList<string> lines)
    {
        Context = context;
        Lines = lines;
    }

    protected LineMarkupContext Context { get; }

    protected IReadOnlyList<string> Lines { get; }

    /// <summary>Gets or sets the line being read. A block reader must move it past what it consumed.</summary>
    protected int Index { get; set; }

    protected List<BlockNode> Output { get; } = [];

    protected ListTreeBuilder Lists { get; } = new();

    protected bool InParagraph => _paragraph.Count > 0;

    protected abstract Regex InlinePattern { get; }

    protected virtual bool LineBreaksAreHard => false;

    public static string[] SplitLines(string text) =>
        text.ReplaceLineEndings("\n").Replace("\t", "    ", StringComparison.Ordinal).Split('\n');

    public List<BlockNode> Parse()
    {
        while (Index < Lines.Count)
        {
            ReadNext();
        }

        FlushAll();
        return Output;
    }

    protected abstract bool TryReadBlock(string line);

    protected abstract void AppendMatch(Match match, List<InlineNode> output);

    protected abstract LineMarkupParser CreateNested(IReadOnlyList<string> lines);

    protected virtual string Unescape(string text) => text;

    /// <summary>Reads lines as a document of their own, such as the content of a quote or a list item.</summary>
    protected List<BlockNode> ParseNested(IReadOnlyList<string> lines)
    {
        if (!Context.CanNest)
        {
            return [new ParagraphNode([new TextRunNode(string.Join(' ', lines.Select(static l => l.Trim())))])];
        }

        Context.Depth++;
        var blocks = CreateNested(lines).Parse();
        Context.Depth--;
        return blocks;
    }

    protected List<InlineNode> Inlines(string text)
    {
        var output = new List<InlineNode>();
        var position = 0;
        foreach (Match match in InlinePattern.Matches(text))
        {
            AppendText(text[position..match.Index], output);
            AppendMatch(match, output);
            position = match.Index + match.Length;
        }

        AppendText(text[position..], output);
        return output;
    }

    protected void AddParagraphLine(string line)
    {
        FlushLists();
        _paragraph.Add(line);
    }

    protected void FlushParagraph()
    {
        if (_paragraph.Count == 0)
        {
            return;
        }

        var inlines = LineBreaksAreHard ? JoinWithBreaks() : Inlines(string.Join(' ', _paragraph.Select(static l => l.Trim())));
        _paragraph.Clear();
        if (inlines.Count > 0)
        {
            Output.Add(new ParagraphNode(inlines));
        }
    }

    protected void FlushLists() => Lists.Flush(Output);

    protected void FlushAll()
    {
        FlushParagraph();
        FlushLists();
    }

    protected void AddBlock(BlockNode block)
    {
        FlushAll();
        Output.Add(block);
    }

    protected void AddBlocks(IEnumerable<BlockNode> blocks)
    {
        FlushAll();
        Output.AddRange(blocks);
    }

    /// <summary>Consumes the lines up to the one that closes the block, which is also consumed.</summary>
    protected List<string> TakeUntil(Func<string, bool> isEnd)
    {
        var taken = new List<string>();
        Index++;
        while (Index < Lines.Count && !isEnd(Lines[Index]))
        {
            taken.Add(Lines[Index++]);
        }

        Index++;
        return taken;
    }

    /// <summary>Consumes the following lines that are blank or indented at least the given amount, without that indentation.</summary>
    protected List<string> TakeIndented(int minimumIndent)
    {
        var taken = new List<string>();
        while (Index < Lines.Count && (IsBlank(Lines[Index]) || IndentOf(Lines[Index]) >= minimumIndent))
        {
            taken.Add(Lines[Index++]);
        }

        while (taken.Count > 0 && IsBlank(taken[^1]))
        {
            taken.RemoveAt(taken.Count - 1);
            Index--;
        }

        return Dedent(taken, minimumIndent);
    }

    protected static List<string> Dedent(IReadOnlyList<string> lines, int minimumIndent = 0)
    {
        var filled = lines.Where(static l => !IsBlank(l)).ToList();
        var indent = filled.Count == 0 ? minimumIndent : Math.Max(minimumIndent, filled.Min(IndentOf));
        return lines.Select(l => l.Length >= indent && !IsBlank(l) ? l[Math.Min(indent, IndentOf(l))..] : string.Empty).ToList();
    }

    protected static bool IsBlank(string line) => string.IsNullOrWhiteSpace(line);

    protected static int IndentOf(string line) => line.Length - line.TrimStart(' ').Length;

    protected string? PeekLine(int offset = 1) => Index + offset < Lines.Count ? Lines[Index + offset] : null;

    /// <summary>Reads an indentation-based list: each item owns the lines indented under it.</summary>
    protected void ReadIndentedList(Regex marker, Func<Match, (bool Ordered, int Start)> describe, bool detectCheckbox = false)
    {
        FlushAll();
        var baseIndent = IndentOf(Lines[Index]);
        var items = new List<ListItemNode>();
        var (ordered, start) = describe(marker.Match(Lines[Index]));
        while (Index < Lines.Count)
        {
            var probe = Index;
            while (probe < Lines.Count && IsBlank(Lines[probe]))
            {
                probe++;
            }

            var match = probe < Lines.Count ? marker.Match(Lines[probe]) : Match.Empty;
            if (!match.Success || IndentOf(Lines[probe]) != baseIndent || describe(match).Ordered != ordered)
            {
                break;
            }

            Index = probe + 1;
            items.Add(ReadListItem(Lines[probe][match.Length..], baseIndent, detectCheckbox));
        }

        Output.Add(new ListNode(ordered, items, start));
    }

    private ListItemNode ReadListItem(string firstLine, int baseIndent, bool detectCheckbox)
    {
        var isChecked = detectCheckbox ? ReadCheckbox(ref firstLine) : null;
        var lines = new List<string> { firstLine.Trim() };
        lines.AddRange(TakeIndented(baseIndent + 1));
        return new ListItemNode(ParseNested(lines), isChecked);
    }

    protected static bool? ReadCheckbox(ref string text)
    {
        var trimmed = text.TrimStart();
        if (trimmed.Length < 4 || trimmed[0] != '[' || trimmed[2] != ']' || trimmed[3] != ' ' || !" xX*-".Contains(trimmed[1], StringComparison.Ordinal))
        {
            return null;
        }

        text = trimmed[4..];
        return trimmed[1] is 'x' or 'X' or '*';
    }

    private void ReadNext()
    {
        var line = Lines[Index];
        if (IsBlank(line))
        {
            FlushParagraph();
            Index++;
            return;
        }

        var before = Index;
        if (TryReadBlock(line))
        {
            if (Index == before)
            {
                Index++;
            }

            return;
        }

        AddParagraphLine(line);
        Index++;
    }

    private List<InlineNode> JoinWithBreaks()
    {
        var output = new List<InlineNode>();
        foreach (var line in _paragraph)
        {
            if (output.Count > 0)
            {
                output.Add(new LineBreakNode(isHard: true));
            }

            output.AddRange(Inlines(line.Trim()));
        }

        return output;
    }

    private void AppendText(string text, List<InlineNode> output)
    {
        if (text.Length > 0)
        {
            output.Add(new TextRunNode(Unescape(text)));
        }
    }
}