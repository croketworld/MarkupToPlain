using System;

namespace MarkupToPlain.Core.Conversion;

/// <summary>Describes a specific feature or construct that lost fidelity during conversion.</summary>
public sealed record LossItem
{
    /// <summary>Initializes a new <see cref="LossItem"/>.</summary>
    public LossItem(string feature, string reason, int occurrences = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(feature);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (occurrences < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(occurrences), occurrences, "Occurrences must be at least 1.");
        }

        Feature = feature.Trim();
        Reason = reason.Trim();
        Occurrences = occurrences;
    }

    /// <summary>Gets the feature or construct name affected by loss.</summary>
    public string Feature { get; }

    /// <summary>Gets the explanation of why fidelity could not be preserved.</summary>
    public string Reason { get; }

    /// <summary>Gets the number of occurrences affected.</summary>
    public int Occurrences { get; }
}
