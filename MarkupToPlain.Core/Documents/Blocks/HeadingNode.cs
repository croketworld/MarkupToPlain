using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents a heading block with a semantic level from 1 to 6.</summary>
public sealed class HeadingNode : BlockNode
{
    private const int MinLevel = 1;
    private const int MaxLevel = 6;

    /// <summary>Initializes a new <see cref="HeadingNode"/>.</summary>
    public HeadingNode(
        int level,
        IReadOnlyList<InlineNode> inlines,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        if (level is < MinLevel or > MaxLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, $"Heading level must be between {MinLevel} and {MaxLevel}.");
        }

        ArgumentNullException.ThrowIfNull(inlines);
        Level = level;
        Inlines = inlines.ToArray();
    }

    /// <summary>Gets the heading level (1 through 6).</summary>
    public int Level { get; }

    /// <summary>Gets the inline content of the heading.</summary>
    public IReadOnlyList<InlineNode> Inlines { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Inlines;
}
