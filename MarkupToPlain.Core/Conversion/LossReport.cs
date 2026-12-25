using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Conversion;

/// <summary>Aggregates information-loss records produced during a conversion.</summary>
public sealed class LossReport
{
    /// <summary>Gets an empty loss report.</summary>
    public static LossReport Empty { get; } = new(Array.Empty<LossItem>());

    /// <summary>Initializes a new <see cref="LossReport"/>.</summary>
    public LossReport(IReadOnlyList<LossItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        Items = items.ToArray();
    }

    /// <summary>Gets the recorded loss items.</summary>
    public IReadOnlyList<LossItem> Items { get; }

    /// <summary>Gets a value indicating whether any information loss was recorded.</summary>
    public bool HasLoss => Items.Count > 0;
}
