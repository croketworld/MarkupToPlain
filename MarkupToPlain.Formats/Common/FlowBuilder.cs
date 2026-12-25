using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Common;

/// <summary>Collects running text and inline nodes into paragraphs, and blocks between them.</summary>
internal sealed partial class FlowBuilder
{
    private readonly StringBuilder _text = new();
    private readonly List<InlineNode> _inlines = [];

    public List<BlockNode> Blocks { get; } = [];

    public void Append(string text) => _text.Append(text);

    public void Append(char character) => _text.Append(character);

    public void Append(InlineNode inline)
    {
        FlushText();
        _inlines.Add(inline);
    }

    public void AddBlock(BlockNode block)
    {
        FlushParagraph();
        Blocks.Add(block);
    }

    /// <summary>Adds what another builder collected: its blocks split the paragraph and its text continues it.</summary>
    public void Merge(FlowBuilder other)
    {
        other.FlushText();
        if (other.Blocks.Count > 0)
        {
            FlushParagraph();
            Blocks.AddRange(other.Blocks);
        }

        foreach (var inline in other._inlines)
        {
            Append(inline);
        }
    }

    public void FlushParagraph()
    {
        FlushText();
        var inlines = Trim(_inlines);
        if (inlines.Count > 0)
        {
            Blocks.Add(new ParagraphNode(inlines));
        }

        _inlines.Clear();
    }

    public List<BlockNode> Finish()
    {
        FlushParagraph();
        return Blocks;
    }

    /// <summary>Returns everything as inline content; paragraphs are joined with spaces.</summary>
    public List<InlineNode> FinishInline()
    {
        var output = new List<InlineNode>();
        foreach (var block in Finish())
        {
            if (output.Count > 0)
            {
                output.Add(new TextRunNode(" "));
            }

            output.AddRange(block switch
            {
                ParagraphNode paragraph => paragraph.Inlines,
                HeadingNode heading => heading.Inlines,
                CodeBlockNode code => [new CodeSpanNode(code.Code)],
                _ => []
            });
        }

        return output;
    }

    private void FlushText()
    {
        if (_text.Length == 0)
        {
            return;
        }

        _inlines.Add(new TextRunNode(WhiteSpace().Replace(_text.ToString(), " ")));
        _text.Clear();
    }

    private static List<InlineNode> Trim(List<InlineNode> inlines)
    {
        var output = new List<InlineNode>(inlines);
        while (output.Count > 0 && IsBlank(output[0]))
        {
            output.RemoveAt(0);
        }

        while (output.Count > 0 && IsBlank(output[^1]))
        {
            output.RemoveAt(output.Count - 1);
        }

        if (output.Count > 0 && output[0] is TextRunNode first)
        {
            output[0] = new TextRunNode(first.Text.TrimStart());
        }

        if (output.Count > 0 && output[^1] is TextRunNode last)
        {
            output[^1] = new TextRunNode(last.Text.TrimEnd());
        }

        return output;
    }

    private static bool IsBlank(InlineNode inline) =>
        inline is LineBreakNode || (inline is TextRunNode text && string.IsNullOrWhiteSpace(text.Text));

    [GeneratedRegex(@"[ \t\r\n]+")]
    private static partial Regex WhiteSpace();
}