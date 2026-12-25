using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Common;

/// <summary>Recognizes the samples of code of word processors and slides.</summary>
internal static class CodeParagraph
{
    /// <summary>A paragraph of several lines in a fixed-width font is a sample of code.</summary>
    public static CodeBlockNode? TryCreate(IEnumerable<InlineNode> inlines)
    {
        var flat = inlines.SelectMany(Flatten).ToList();
        var isCode = flat.Exists(static i => i is LineBreakNode) && flat.Exists(static i => i is CodeSpanNode) &&
            flat.TrueForAll(static i => i is LineBreakNode or CodeSpanNode || (i is TextRunNode text && string.IsNullOrWhiteSpace(text.Text)));
        return isCode ? new CodeBlockNode(string.Concat(flat.Select(PlainText))) : null;
    }

    public static string PlainText(InlineNode inline) =>
        inline switch
        {
            CodeSpanNode code => code.Code,
            TextRunNode text => text.Text,
            LineBreakNode => "\n",
            _ => string.Concat(inline.EnumerateChildren().OfType<InlineNode>().Select(PlainText))
        };

    private static IEnumerable<InlineNode> Flatten(InlineNode inline) =>
        inline is StrongNode or EmphasisNode ? inline.EnumerateChildren().OfType<InlineNode>().SelectMany(Flatten) : [inline];
}