using System;
using System.Collections.Generic;
using System.Threading;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;

namespace MarkupToPlain.Core.Transformations;

/// <summary>Drops blocks of a specified node kind (such as <c>CodeBlock</c>, <c>Table</c>, or <c>Unknown</c>).</summary>
public sealed class DropBlockKindTransformation : ITransformation
{
    private readonly string _blockKind;

    /// <summary>Initializes a new <see cref="DropBlockKindTransformation"/>.</summary>
    public DropBlockKindTransformation(string blockKind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blockKind);
        _blockKind = blockKind.Trim();
    }

    /// <inheritdoc />
    public string Name => "DropBlockKind";

    /// <inheritdoc />
    public Document Apply(Document document, TransformationContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(context);

        var filtered = FilterBlocks(document.Blocks, cancellationToken);
        return new Document(filtered, document.Metadata, document.Footnotes, document.Endnotes, document.StructuredData);
    }

    private List<BlockNode> FilterBlocks(IReadOnlyList<BlockNode> blocks, CancellationToken cancellationToken)
    {
        var result = new List<BlockNode>();
        for (var i = 0; i < blocks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AppendIfRetained(blocks[i], result, cancellationToken);
        }

        return result;
    }

    private void AppendIfRetained(BlockNode block, List<BlockNode> result, CancellationToken cancellationToken)
    {
        if (MatchesKind(block, _blockKind))
        {
            return;
        }

        result.Add(block switch
        {
            SectionNode section => new SectionNode(FilterBlocks(section.Children, cancellationToken), section.Title, section.Id, section.Attributes),
            BlockQuoteNode quote => new BlockQuoteNode(FilterBlocks(quote.Children, cancellationToken), quote.Id, quote.Attributes),
            _ => block
        });
    }

    private static bool MatchesKind(BlockNode block, string kind) =>
        kind.ToUpperInvariant() switch
        {
            "HEADING" or "HEADINGNODE" => block is HeadingNode,
            "PARAGRAPH" or "PARAGRAPHNODE" => block is ParagraphNode,
            "BLOCKQUOTE" or "BLOCKQUOTENODE" => block is BlockQuoteNode,
            "CODEBLOCK" or "CODEBLOCKNODE" => block is CodeBlockNode,
            "LIST" or "LISTNODE" => block is ListNode,
            "TABLE" or "TABLENODE" => block is TableNode,
            "THEMATICBREAK" or "THEMATICBREAKNODE" => block is ThematicBreakNode,
            "UNKNOWN" or "UNKNOWNNODE" => block is UnknownNode,
            _ => false
        };
}
