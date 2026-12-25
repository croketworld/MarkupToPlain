using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents a row inside a <see cref="TableNode"/>.</summary>
public sealed class TableRowNode : DocumentNode
{
    /// <summary>Initializes a new <see cref="TableRowNode"/>.</summary>
    public TableRowNode(
        IReadOnlyList<TableCellNode> cells,
        bool isHeader = false,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(cells);
        Cells = cells.ToArray();
        IsHeader = isHeader;
    }

    /// <summary>Gets whether this row is part of the table header.</summary>
    public bool IsHeader { get; }

    /// <summary>Gets the cells in this row.</summary>
    public IReadOnlyList<TableCellNode> Cells { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Cells;
}
