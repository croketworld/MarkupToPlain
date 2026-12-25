using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Resources;

namespace MarkupToPlain.Core.Documents;

/// <summary>Represents the format-independent intermediate document model (IR).</summary>
public sealed class Document
{
    /// <summary>Initializes a new <see cref="Document"/>.</summary>
    public Document(
        IReadOnlyList<BlockNode> blocks,
        DocumentMetadata? metadata = null,
        IReadOnlyList<FootnoteNode>? footnotes = null,
        IReadOnlyList<EndnoteNode>? endnotes = null,
        StructuredValue? structuredData = null,
        object? source = null)
    {
        ArgumentNullException.ThrowIfNull(blocks);

        Blocks = blocks.ToArray();
        Metadata = metadata ?? DocumentMetadata.Empty;
        Footnotes = footnotes is null ? Array.Empty<FootnoteNode>() : footnotes.ToArray();
        Endnotes = endnotes is null ? Array.Empty<EndnoteNode>() : endnotes.ToArray();
        StructuredData = structuredData;
        Source = source;
    }

    /// <summary>Gets the ordered top-level block nodes.</summary>
    public IReadOnlyList<BlockNode> Blocks { get; }

    /// <summary>Gets document-level metadata.</summary>
    public DocumentMetadata Metadata { get; }

    /// <summary>Gets document footnotes.</summary>
    public IReadOnlyList<FootnoteNode> Footnotes { get; }

    /// <summary>Gets document endnotes.</summary>
    public IReadOnlyList<EndnoteNode> Endnotes { get; }

    /// <summary>Gets optional typed structured payload for data/configuration formats.</summary>
    public StructuredValue? StructuredData { get; }

    /// <summary>Gets the parsed original, when its format holds more than this model and its writer can use it. Transformations discard it.</summary>
    public object? Source { get; }

    /// <summary>Computes the maximum nesting depth across all blocks, footnotes, and endnotes.</summary>
    public int ComputeMaxDepth()
    {
        var max = 0;
        for (var i = 0; i < Blocks.Count; i++)
        {
            max = Math.Max(max, Blocks[i].ComputeDepth());
        }

        for (var i = 0; i < Footnotes.Count; i++)
        {
            max = Math.Max(max, Footnotes[i].ComputeDepth());
        }

        for (var i = 0; i < Endnotes.Count; i++)
        {
            max = Math.Max(max, Endnotes[i].ComputeDepth());
        }

        return max;
    }

    /// <summary>Counts total IR nodes contained in this document.</summary>
    public int CountTotalNodes()
    {
        var total = 0;
        for (var i = 0; i < Blocks.Count; i++)
        {
            total += Blocks[i].CountNodes();
        }

        for (var i = 0; i < Footnotes.Count; i++)
        {
            total += Footnotes[i].CountNodes();
        }

        for (var i = 0; i < Endnotes.Count; i++)
        {
            total += Endnotes[i].CountNodes();
        }

        return total;
    }

    /// <summary>Validates depth and node-count safety limits against <paramref name="options"/>.</summary>
    public IReadOnlyList<Diagnostic> ValidateLimits(ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var diagnostics = new List<Diagnostic>();

        var depth = ComputeMaxDepth();
        if (depth > options.MaxDepth)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.DepthLimitExceeded,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.DocumentDepthExceeded, depth, options.MaxDepth)));
        }

        var nodes = CountTotalNodes();
        if (nodes > options.MaxNodes)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.NodeLimitExceeded,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.DocumentNodeCountExceeded, nodes, options.MaxNodes)));
        }

        return diagnostics;
    }
}
