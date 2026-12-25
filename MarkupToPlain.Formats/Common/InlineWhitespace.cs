using System.Collections.Generic;
using System.Text.RegularExpressions;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Common;

/// <summary>Collapses the spaces and line ends of running text the way a browser does.</summary>
internal sealed partial class InlineWhitespace
{
    private bool _afterSpace = true;

    public static List<InlineNode> Collapse(IReadOnlyList<InlineNode> inlines)
    {
        var output = new InlineWhitespace().Rebuild(inlines);
        while (output.Count > 0 && output[^1] is TextRunNode last)
        {
            var text = last.Text.TrimEnd(' ');
            output.RemoveAt(output.Count - 1);
            if (text.Length > 0)
            {
                output.Add(new TextRunNode(text));
                break;
            }
        }

        return output;
    }

    private List<InlineNode> Rebuild(IReadOnlyList<InlineNode> inlines)
    {
        var output = new List<InlineNode>(inlines.Count);
        foreach (var inline in inlines)
        {
            if (Rebuild(inline) is { } rebuilt)
            {
                output.Add(rebuilt);
            }
        }

        return output;
    }

    private InlineNode? Rebuild(InlineNode inline)
    {
        switch (inline)
        {
            case TextRunNode text:
                return RebuildText(text.Text);
            case EmphasisNode emphasis:
                return new EmphasisNode(Rebuild(emphasis.Inlines));
            case StrongNode strong:
                return new StrongNode(Rebuild(strong.Inlines));
            case LinkNode link:
                return new LinkNode(link.Target, Rebuild(link.Inlines), link.Title);
            case LineBreakNode:
                _afterSpace = true;
                return inline;
            default:
                _afterSpace = false;
                return inline;
        }
    }

    private TextRunNode? RebuildText(string text)
    {
        var collapsed = SpacePattern().Replace(text, " ");
        if (_afterSpace)
        {
            collapsed = collapsed.TrimStart(' ');
        }

        if (collapsed.Length == 0)
        {
            return null;
        }

        _afterSpace = collapsed[^1] == ' ';
        return new TextRunNode(collapsed);
    }

    [GeneratedRegex(@"[ \t\r\n\f]+")]
    private static partial Regex SpacePattern();
}