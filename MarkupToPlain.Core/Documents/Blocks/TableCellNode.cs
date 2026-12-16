using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents a table cell containing block nodes.</summary>
public sealed class TableCellNode : DocumentNode
{
    /// <summary>Initializes a new <see cref="TableCellNode"/>.</summary>
    public TableCellNode(
        IReadOnlyList<BlockNode> blocks,
        bool isHeader = false,
        int columnSpan = 1,
        int rowSpan = 1,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        if (columnSpan < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(columnSpan), columnSpan, "ColumnSpan must be at least 1.");
        }

        if (rowSpan < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(rowSpan), rowSpan, "RowSpan must be at least 1.");
        }

        Blocks = blocks.ToArray();
        IsHeader = isHeader;
        ColumnSpan = columnSpan;
        RowSpan = rowSpan;
    }

    /// <summary>Gets whether this cell is a header cell.</summary>
    public bool IsHeader { get; }

    /// <summary>Gets the number of columns spanned.</summary>
    public int ColumnSpan { get; }

    /// <summary>Gets the number of rows spanned.</summary>
    public int RowSpan { get; }

    /// <summary>Gets the block content of this cell.</summary>
    public IReadOnlyList<BlockNode> Blocks { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Blocks;
}
