using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Documents.Blocks;

/// <summary>Represents a structured table block.</summary>
public sealed class TableNode : BlockNode
{
    /// <summary>Initializes a new <see cref="TableNode"/>.</summary>
    public TableNode(
        IReadOnlyList<TableRowNode> rows,
        string? caption = null,
        string? id = null,
        IReadOnlyList<DocumentProperty>? attributes = null)
        : base(id, attributes)
    {
        ArgumentNullException.ThrowIfNull(rows);
        Rows = rows.ToArray();
        Caption = string.IsNullOrWhiteSpace(caption) ? null : caption.Trim();
    }

    /// <summary>Gets the optional table caption.</summary>
    public string? Caption { get; }

    /// <summary>Gets the ordered table rows.</summary>
    public IReadOnlyList<TableRowNode> Rows { get; }

    /// <inheritdoc />
    public override IEnumerable<DocumentNode> EnumerateChildren() => Rows;
}
