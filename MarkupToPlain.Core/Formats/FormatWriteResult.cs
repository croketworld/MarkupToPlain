using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;

namespace MarkupToPlain.Core.Formats;

/// <summary>Represents the result of writing an intermediate document to a target format.</summary>
public sealed class FormatWriteResult
{
    /// <summary>Initializes a new <see cref="FormatWriteResult"/>.</summary>
    public FormatWriteResult(
        bool succeeded,
        string? textContent = null,
        IReadOnlyList<Diagnostic>? diagnostics = null,
        IReadOnlyList<LossItem>? lossItems = null)
    {
        Succeeded = succeeded;
        TextContent = textContent;
        Diagnostics = diagnostics is null ? Array.Empty<Diagnostic>() : diagnostics.ToArray();
        LossItems = lossItems is null ? Array.Empty<LossItem>() : lossItems.ToArray();
    }

    /// <summary>Gets whether writing completed without fatal errors.</summary>
    public bool Succeeded { get; }

    /// <summary>Gets optional serialized text content when writing a text-based format.</summary>
    public string? TextContent { get; }

    /// <summary>Gets diagnostics emitted during writing.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    /// <summary>Gets known information-loss items introduced by the target serialization.</summary>
    public IReadOnlyList<LossItem> LossItems { get; }
}
