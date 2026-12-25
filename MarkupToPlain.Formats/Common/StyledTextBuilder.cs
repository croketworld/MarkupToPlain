using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Common;

/// <summary>Direct formatting of a run in word processors.</summary>
internal readonly record struct RunStyle(bool Bold, bool Italic, bool Code, string? Link = null);

/// <summary>Joins the many small runs of a word processor paragraph into as few nested nodes as possible.</summary>
internal sealed class StyledTextBuilder
{
    private readonly List<Piece> _pieces = [];

    public bool IsEmpty => _pieces.Count == 0;

    public void Add(string text, RunStyle style = default)
    {
        if (text.Length == 0)
        {
            return;
        }

        // Spaces take the style of what is before them, and none at the edges, so that marks always touch the words.
        var isSpace = string.IsNullOrWhiteSpace(text);
        if (_pieces.Count > 0 && _pieces[^1] is { Node: null } last && (last.Style == style || (isSpace && last.Style.Link == style.Link)))
        {
            _pieces[^1] = last with { Text = last.Text + text };
            return;
        }

        _pieces.Add(new Piece(text, style, null));
    }

    public void Add(InlineNode node, RunStyle style = default) => _pieces.Add(new Piece(string.Empty, style, node));

    public List<InlineNode> Build()
    {
        while (_pieces.Count > 0 && _pieces[0].Node is LineBreakNode)
        {
            _pieces.RemoveAt(0);
        }

        while (_pieces.Count > 0 && _pieces[^1].Node is LineBreakNode)
        {
            _pieces.RemoveAt(_pieces.Count - 1);
        }

        var pieces = SplitEdges();
        return Group(pieces, static p => p.Style.Link, static (link, inner) => new LinkNode(link, BuildBold(inner)), BuildBold);
    }

    private List<Piece> SplitEdges()
    {
        var output = new List<Piece>(_pieces.Count);
        foreach (var piece in _pieces)
        {
            if (piece.Node is not null || piece.Style is { Bold: false, Italic: false })
            {
                output.Add(piece);
                continue;
            }

            var core = piece.Text.Trim();
            if (core.Length == 0)
            {
                output.Add(piece with { Style = new RunStyle(false, false, false, piece.Style.Link) });
                continue;
            }

            var start = piece.Text.IndexOf(core, StringComparison.Ordinal);
            var plain = new RunStyle(false, false, false, piece.Style.Link);
            AddIfAny(output, new Piece(piece.Text[..start], plain, null));
            output.Add(piece with { Text = core });
            AddIfAny(output, new Piece(piece.Text[(start + core.Length)..], plain, null));
        }

        return output;
    }

    private static void AddIfAny(List<Piece> output, Piece piece)
    {
        if (piece.Text.Length > 0)
        {
            output.Add(piece);
        }
    }

    private static List<InlineNode> BuildBold(List<Piece> pieces) =>
        Group(pieces, static p => p.Style.Bold ? "b" : null, static (_, inner) => new StrongNode(BuildItalic(inner)), BuildItalic);

    private static List<InlineNode> BuildItalic(List<Piece> pieces) =>
        Group(pieces, static p => p.Style.Italic ? "i" : null, static (_, inner) => new EmphasisNode(BuildLeaves(inner)), BuildLeaves);

    private static List<InlineNode> BuildLeaves(List<Piece> pieces) =>
        pieces.Select(static p => p.Node ?? (p.Style.Code ? new CodeSpanNode(p.Text) : new TextRunNode(p.Text))).ToList();

    private static List<InlineNode> Group(
        List<Piece> pieces,
        Func<Piece, string?> key,
        Func<string, List<Piece>, InlineNode> wrap,
        Func<List<Piece>, List<InlineNode>> next)
    {
        var output = new List<InlineNode>();
        var index = 0;
        while (index < pieces.Count)
        {
            var current = key(pieces[index]);
            var end = index;
            while (end < pieces.Count && key(pieces[end]) == current)
            {
                end++;
            }

            var group = pieces.GetRange(index, end - index);
            if (current is null)
            {
                output.AddRange(next(group));
            }
            else
            {
                output.Add(wrap(current, group));
            }

            index = end;
        }

        return output;
    }

    private readonly record struct Piece(string Text, RunStyle Style, InlineNode? Node);
}