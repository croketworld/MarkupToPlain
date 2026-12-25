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
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Pdf;

/// <summary>A PDF only says where each letter goes. This class finds the columns, paragraphs, lists, and tables again.</summary>
internal sealed class PdfLayout
{
    private const int MinimumColumnLines = 6;

    private readonly double _bodySize;
    private readonly List<double> _headingSizes;
    private readonly List<BlockNode> _blocks = [];
    private readonly ListTreeBuilder _lists = new();
    private bool _isPageStart;

    public PdfLayout(IReadOnlyCollection<PdfLine> lines)
    {
        var sizes = lines.GroupBy(static l => Math.Round(l.Size)).ToDictionary(static g => g.Key, static g => g.Sum(static l => l.Text.Length));
        _bodySize = BodySize(lines);
        _headingSizes = sizes.Keys.Where(s => s > _bodySize * 1.12).OrderDescending().ToList();
    }

    /// <summary>The size of most of the text.</summary>
    public static double BodySize(IReadOnlyCollection<PdfLine> lines) =>
        lines.Count == 0 ? 0 : lines.GroupBy(static l => Math.Round(l.Size)).MaxBy(static g => g.Sum(static l => l.Text.Length))!.Key;

    public List<BlockNode> Finish()
    {
        _lists.Flush(_blocks);
        return _blocks;
    }

    public void AddPage(List<PdfLine> lines, double pageWidth)
    {
        _isPageStart = true;
        var margin = lines.Count == 0 ? 0 : lines.Min(static l => l.Left);
        var index = 0;
        while (index < lines.Count)
        {
            var (count, split) = FindColumns(lines, index);
            if (count > 0 && !IsEndOfParagraph(lines, index, split))
            {
                var run = lines.GetRange(index, count);
                AddFlow(Slice(run, double.NegativeInfinity, split), split);
                AddFlow(Slice(run, split, double.PositiveInfinity), pageWidth - margin);
                index += count;
                continue;
            }

            var start = index;
            while (index < lines.Count && (index == start || FindColumns(lines, index) is var (next, edge) && (next == 0 || IsEndOfParagraph(lines, index, edge))))
            {
                index++;
            }

            AddFlow(lines.GetRange(start, index - start), pageWidth - margin);
        }
    }

    /// <summary>The short last line of a paragraph above the columns fits in the first column, but it is not part of it.</summary>
    private static bool IsEndOfParagraph(List<PdfLine> lines, int index, double split) =>
        index > 0 && lines[index - 1].Left < split && lines[index - 1].Right > split && lines[index].Right < split &&
        lines[index - 1].Baseline - lines[index].Baseline < lines[index].Size * 1.7 && Math.Abs(lines[index - 1].Size - lines[index].Size) < 0.6;

    /// <summary>The lines of one side of the page, divided again when that side has columns too.</summary>
    private static List<PdfLine> Slice(List<PdfLine> run, double start, double end)
    {
        var side = PdfLine.Group(run.Select(l => l.Slice(start, end)).OfType<PdfLine>().SelectMany(static l => l.Words));
        var (count, split) = FindColumns(side, 0);
        return count < side.Count || count == 0
            ? side
            : [.. Slice(side, double.NegativeInfinity, split), .. Slice(side, split, double.PositiveInfinity)];
    }

    /// <summary>
    /// Looks for lines crossed by one empty strip with independent text on both sides: running text, or lines at different heights.
    /// In a table, on the contrary, the texts of both sides are short and share the baseline.
    /// </summary>
    private static (int Count, double Split) FindColumns(List<PdfLine> lines, int index)
    {
        var (count, gaps) = CommonGaps(lines, index);
        var run = lines.GetRange(index, count);
        foreach (var (start, end) in gaps)
        {
            var middle = (start + end) / 2;
            var left = run.Select(l => l.Slice(double.NegativeInfinity, middle)).ToArray();
            var right = run.Select(l => l.Slice(middle, double.PositiveInfinity)).ToArray();
            var shorter = Math.Min(left.Count(static l => l is not null), right.Count(static l => l is not null));
            var aligned = left.Zip(right).Count(static p => p.First is not null && p.Second is not null && Math.Abs(p.First.Baseline - p.Second.Baseline) < p.First.Size * 0.12);
            var isIndependent = shorter >= 2 && aligned <= shorter / 2 && end - start >= run[0].Size * 1.5;
            if (isIndependent || (shorter >= MinimumColumnLines && IsProse(left) && IsProse(right)))
            {
                return (count, middle);
            }
        }

        return (0, 0);
    }

    private static bool IsProse(IEnumerable<PdfLine?> side)
    {
        var lines = side.OfType<PdfLine>().ToArray();
        return lines.Average(static l => l.Text.Length) >= 22 && lines.Average(static l => l.Words.Count) >= 3.5;
    }

    /// <summary>Counts the lines from the given one that share an empty strip with text on both sides.</summary>
    private static (int Count, List<(double Start, double End)> Gaps) CommonGaps(List<PdfLine> lines, int index)
    {
        List<(double Start, double End)> common = [(double.NegativeInfinity, double.PositiveInfinity)];
        List<(double Start, double End)> best = [];
        var count = 0;
        var left = double.PositiveInfinity;
        var right = double.NegativeInfinity;
        for (var i = index; i < lines.Count; i++)
        {
            var minimum = lines[i].Size * 0.9;
            var gaps = lines[i].Gaps(minimum);
            common = common.SelectMany(a => gaps.Select(b => (Start: Math.Max(a.Start, b.Start), End: Math.Min(a.End, b.End))))
                .Where(g => g.End - g.Start >= minimum).ToList();
            left = Math.Min(left, lines[i].Left);
            right = Math.Max(right, lines[i].Right);
            var inner = common.Where(g => g.Start >= left && g.End <= right).ToList();
            if (inner.Count > 0)
            {
                // A line far below, on one side only, starts something else.
                var isApart = i > index && lines[i - 1].Baseline - lines[i].Baseline > lines[i].Size * 2.5 && inner.TrueForAll(g => lines[i].Right <= g.Start || lines[i].Left >= g.End);
                if (isApart && count > 0)
                {
                    break;
                }

                best = inner;
                count = i - index + 1;
            }
            else if (common.Count == 0 || count > 0)
            {
                break;
            }
        }

        return (TrimEnd(lines, index, count, best), best);
    }

    /// <summary>Leaves out the last lines of one side when they are far below or have another size: they start something else.</summary>
    private static int TrimEnd(List<PdfLine> lines, int index, int count, List<(double Start, double End)> gaps)
    {
        var last = index + count - 1;
        while (last > index && !gaps.Exists(g => lines[last].Left < g.Start && lines[last].Right > g.End))
        {
            last--;
        }

        for (var i = last + 1; i < index + count; i++)
        {
            if (lines[i - 1].Baseline - lines[i].Baseline > lines[i].Size * 3 || lines[i].Size > lines[i - 1].Size * 1.12)
            {
                return i - index;
            }
        }

        return count;
    }
    private void AddFlow(List<PdfLine> lines, double? pageRight = null)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var left = lines.Min(static l => l.Left);
        var right = lines.Where(l => l.Size > _bodySize * 0.9).Select(static l => l.Right).DefaultIfEmpty(lines[0].Right).Max();
        if (pageRight > right && lines.Count(l => l.Right > right - ((right - left) * 0.1)) < 3)
        {
            // Too few long lines to know where the text wraps: the margins of the page tell it.
            right = pageRight.Value;
        }

        var spacing = LineSpacing(lines);
        var index = 0;
        while (index < lines.Count)
        {
            index += AddCode(lines, index) is var code and > 0 ? code
                : AddTable(lines, index, spacing) is var table and > 0 ? table
                : AddParagraph(lines, index, new Area(left, right, spacing));
            _isPageStart = false;
        }
    }

    /// <summary>The usual distance between two lines of the same paragraph, relative to the size of the letters.</summary>
    private static double LineSpacing(List<PdfLine> lines)
    {
        var distances = lines.Zip(lines.Skip(1), static (a, b) => (a.Baseline - b.Baseline) / Math.Max(a.Size, 1)).Where(static d => d is > 0.8 and < 2.2).Order().ToArray();
        return distances.Length == 0 ? 1.4 : Math.Min(distances[distances.Length / 4], 1.8);
    }

    private int AddCode(List<PdfLine> lines, int index)
    {
        var count = lines.Skip(index).TakeWhile(static l => l.IsCode).Count();
        if (count == 0 || lines.TrueForAll(static l => l.IsCode))
        {
            return 0;
        }

        var run = lines.GetRange(index, count);
        var left = run.Min(static l => l.Left);
        _lists.Flush(_blocks);
        var code = new StringBuilder(run[0].ToCode(left));
        for (var i = 1; i < count; i++)
        {
            var isAfterBlank = run[i - 1].Baseline - run[i].Baseline > run[i].Size * 1.9;
            code.Append(isAfterBlank ? "\n\n" : "\n").Append(run[i].ToCode(left));
        }

        _blocks.Add(new CodeBlockNode(code.ToString()));
        return count;
    }

    private int AddTable(List<PdfLine> lines, int index, double spacing)
    {
        var (count, edges) = FindTable(lines, index, spacing);
        if (count < 2)
        {
            return 0;
        }

        var run = lines.GetRange(index, count);        var rows = new List<List<StyledTextBuilder>>();
        for (var i = 0; i < run.Count; i++)
        {
            var isWrapped = i > 0 && run[i].Left > edges[0] && run[i - 1].Baseline - run[i].Baseline <= run[i].Size * (spacing + 0.15);
            if (!isWrapped)
            {
                rows.Add(Enumerable.Range(0, edges.Length + 1).Select(static _ => new StyledTextBuilder()).ToList());
            }

            for (var column = 0; column <= edges.Length; column++)
            {
                var piece = run[i].Slice(column == 0 ? double.NegativeInfinity : edges[column - 1], column == edges.Length ? double.PositiveInfinity : edges[column]);
                if (piece is not null)
                {
                    var cell = rows[^1][column];
                    cell.Add(cell.IsEmpty ? string.Empty : " ");
                    piece.AppendTo(cell);
                }
            }
        }

        _lists.Flush(_blocks);
        _blocks.Add(new TableNode(rows.Select(static r => new TableRowNode(r.Select(CreateCell).ToArray())).ToArray()));
        return count;
    }

    /// <summary>A table is a run of close lines with the same empty strips and text in several columns.</summary>
    private static (int Count, double[] Edges) FindTable(List<PdfLine> lines, int index, double spacing)
    {
        List<(double Start, double End, double Widest)> common = [];
        var count = 0;
        var fullRows = 0;
        for (var i = index; i < lines.Count; i++)
        {
            var line = lines[i];
            var distance = i == index ? 0 : lines[i - 1].Baseline - line.Baseline;
            var minimum = line.Size * 0.6;
            var gaps = line.Gaps(minimum).Select(static g => (g.Start, g.End, Widest: double.IsFinite(g.End - g.Start) ? g.End - g.Start : 0));
            var next = i == index
                ? gaps.Where(static g => g.Widest > 0).ToList()
                : common.SelectMany(a => gaps.Select(b => (Start: Math.Max(a.Start, b.Start), End: Math.Min(a.End, b.End), Widest: Math.Max(a.Widest, b.Widest))))
                    .Where(g => g.End - g.Start >= minimum).ToList();
            var isFull = next.Exists(g => line.Left < g.Start && line.Right > g.End);            if (next.Count == 0 || distance > line.Size * 3.5 || (!isFull && distance > line.Size * (spacing + 0.15)))
            {
                break;
            }

            common = next;
            if (isFull)
            {
                count = i - index + 1;
                fullRows++;
            }
            else if (line.Left > common[0].Start)
            {
                count = i - index + 1;
            }
        }

        // The spaces of justified text can match by chance in two lines, but they are never this wide.
        var edges = common.Where(g => g.Widest >= lines[index].Size * 1.5).Select(static g => (g.Start + g.End) / 2).Order().ToArray();
        return fullRows < 2 || edges.Length == 0 ? (0, []) : (count, edges);
    }

    private static TableCellNode CreateCell(StyledTextBuilder text) => new(text.IsEmpty ? [] : [new ParagraphNode(text.Build())]);

    private int AddParagraph(List<PdfLine> lines, int index, Area area)
    {
        var first = lines[index];
        var marker = PdfLine.MarkerPattern().Match(first.Text);
        var count = 1;
        area = area with { Right = RightEdge(lines, index, area) };
        while (index + count < lines.Count && Continues(lines[index + count - 1], lines[index + count], first, area))
        {
            count++;
        }

        var run = lines.GetRange(index, count);
        var text = new StyledTextBuilder();
        AppendLines(run, text);
        var inlines = text.Build();
        var level = _headingSizes.FindIndex(s => Math.Abs(s - Math.Round(first.Size)) < 0.5);
        if (level >= 0 && run.Sum(static l => l.Text.Length) < 250)
        {
            _lists.Flush(_blocks);
            _blocks.Add(new HeadingNode(Math.Min(level + 1, 6), inlines));
        }
        else if (marker.Success && marker.Length < first.Text.Length && inlines[0] is TextRunNode start && start.Text.StartsWith(marker.Value, StringComparison.Ordinal))
        {
            inlines[0] = new TextRunNode(start.Text[marker.Length..].TrimStart());
            var isOrdered = marker.Groups["number"].Success;
            _lists.Add((int)Math.Round(first.Left / 6), isOrdered, [new ParagraphNode(inlines)], start: isOrdered ? int.Parse(marker.Groups["number"].Value, CultureInfo.InvariantCulture) : 1);
        }
        else if (!TryJoinPages(inlines))
        {
            _lists.Flush(_blocks);
            _blocks.Add(new ParagraphNode(inlines));
        }

        return count;
    }

    /// <summary>Text in a narrow box wraps at the edge of the box and not at the edge of the page.</summary>
    private static double RightEdge(List<PdfLine> lines, int index, Area area)
    {
        var end = index + 1;
        while (end < lines.Count && lines[end - 1].Baseline - lines[end].Baseline <= lines[end].Size * (area.Spacing + 0.35) && !lines[end].HasMarker)
        {
            end++;
        }

        var box = lines.GetRange(index, end - index);
        var right = box.Max(static l => l.Right);
        var width = right - box.Min(static l => l.Left);
        return box.Count >= 4 && box.Count(l => l.Right > right - (width * 0.2)) >= box.Count / 2 ? right : area.Right;
    }

    /// <summary>A paragraph goes on when the lines are close, look alike, and the first word below did not fit above.</summary>
    private static bool Continues(PdfLine previous, PdfLine next, PdfLine first, Area area)
    {
        var distance = previous.Baseline - next.Baseline;
        if (distance > next.Size * (area.Spacing + 0.35) || Math.Abs(previous.Size - next.Size) > next.Size * 0.12 || next.HasMarker || next.IsCode)
        {
            return false;
        }

        var isIndented = next.Left > Math.Min(previous.Left, area.Left) + next.Size && previous.Left <= first.Left + 1 && next.Left > first.Left + (next.Size * 0.9) && !first.HasMarker;
        var wouldFit = previous.Right + (next.Size * 0.3) + (next.Words[0].Right - next.Words[0].Left) < area.Right - (next.Size * 0.5);
        return !isIndented && !wouldFit;
    }

    private static void AppendLines(List<PdfLine> lines, StyledTextBuilder output)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var words = lines[i].Words;
            var isBroken = i + 1 < lines.Count && IsBrokenWord(words[^1].Text, lines[i + 1].Words[0].Text);
            if (isBroken)
            {
                words[^1] = words[^1] with { Text = words[^1].Text[..^1] };
            }

            lines[i].AppendTo(output);
            var isLast = i + 1 == lines.Count;
            output.Add(isBroken || isLast ? string.Empty : " ", isLast || words[^1].Style.Link != lines[i + 1].Words[0].Style.Link ? default : words[^1].Style);
        }
    }

    private static bool IsBrokenWord(string end, string start) =>
        end.Length > 2 && end[^1] is '-' or '\u00AD' or '‐' && char.IsLetter(end[^2]) && char.IsLower(start[0]);

    /// <summary>Joins a paragraph cut by the end of a page or column with its other half.</summary>
    private bool TryJoinPages(List<InlineNode> inlines)
    {
        if (!_isPageStart || _lists.HasItems || _blocks is not [.., ParagraphNode previous] || inlines[0] is not TextRunNode first ||
            previous.Inlines.Count == 0 || previous.Inlines[^1] is not TextRunNode last || last.Text.Length == 0 || first.Text.Length == 0 ||
            !char.IsLower(first.Text[0]) || last.Text[^1] is '.' or '!' or '?' or ':' or '»' or '”')
        {
            return false;
        }

        var joined = IsBrokenWord(last.Text, first.Text) ? last.Text[..^1] + first.Text : string.Concat(last.Text, " ", first.Text);
        _blocks[^1] = new ParagraphNode([.. previous.Inlines.SkipLast(1), new TextRunNode(joined), .. inlines.Skip(1)]);
        return true;
    }

    private readonly record struct Area(double Left, double Right, double Spacing);
}