using System;
using System.Collections.Generic;
using System.Threading;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Core.Transformations;

/// <summary>Replaces literal substrings across text runs.</summary>
public sealed class ReplaceTextTransformation : ITransformation
{
    private readonly string _find;
    private readonly string _replaceWith;

    /// <summary>Initializes a new <see cref="ReplaceTextTransformation"/>.</summary>
    public ReplaceTextTransformation(string find, string replaceWith)
    {
        ArgumentException.ThrowIfNullOrEmpty(find);
        ArgumentNullException.ThrowIfNull(replaceWith);
        _find = find;
        _replaceWith = replaceWith;
    }

    /// <inheritdoc />
    public string Name => "ReplaceText";

    /// <inheritdoc />
    public Document Apply(Document document, TransformationContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(context);

        var blocks = RewriteBlocks(document.Blocks, cancellationToken);
        return new Document(blocks, document.Metadata, document.Footnotes, document.Endnotes, document.StructuredData);
    }

    private List<BlockNode> RewriteBlocks(IReadOnlyList<BlockNode> blocks, CancellationToken cancellationToken)
    {
        var result = new List<BlockNode>(blocks.Count);
        for (var i = 0; i < blocks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Add(RewriteBlock(blocks[i], cancellationToken));
        }

        return result;
    }

    private BlockNode RewriteBlock(BlockNode block, CancellationToken cancellationToken) =>
        block switch
        {
            SectionNode section => new SectionNode(RewriteBlocks(section.Children, cancellationToken), section.Title, section.Id, section.Attributes),
            HeadingNode heading => new HeadingNode(heading.Level, RewriteInlines(heading.Inlines), heading.Id, heading.Attributes),
            ParagraphNode paragraph => new ParagraphNode(RewriteInlines(paragraph.Inlines), paragraph.Id, paragraph.Attributes),
            BlockQuoteNode quote => new BlockQuoteNode(RewriteBlocks(quote.Children, cancellationToken), quote.Id, quote.Attributes),
            _ => block
        };

    private List<InlineNode> RewriteInlines(IReadOnlyList<InlineNode> inlines)
    {
        var result = new List<InlineNode>(inlines.Count);
        for (var i = 0; i < inlines.Count; i++)
        {
            result.Add(RewriteInline(inlines[i]));
        }

        return result;
    }

    private InlineNode RewriteInline(InlineNode inline) =>
        inline switch
        {
            TextRunNode text => new TextRunNode(text.Text.Replace(_find, _replaceWith, StringComparison.Ordinal), text.Id, text.Attributes),
            EmphasisNode em => new EmphasisNode(RewriteInlines(em.Inlines), em.Id, em.Attributes),
            StrongNode strong => new StrongNode(RewriteInlines(strong.Inlines), strong.Id, strong.Attributes),
            LinkNode link => new LinkNode(link.Target, RewriteInlines(link.Inlines), link.Title, link.Id, link.Attributes),
            _ => inline
        };
}
