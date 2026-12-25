using System;

namespace MarkupToPlain.Core.Diagnostics;

/// <summary>Represents a source location associated with a diagnostic.</summary>
public sealed record DiagnosticLocation
{
    /// <summary>Initializes a new <see cref="DiagnosticLocation"/> instance.</summary>
    /// <param name="line">One-based line number, if available.</param>
    /// <param name="column">One-based column number, if available.</param>
    /// <param name="sourceName">Logical source name or relative identifier without private host paths.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="line"/> or <paramref name="column"/> is less than 1.</exception>
    public DiagnosticLocation(int? line = null, int? column = null, string? sourceName = null)
    {
        if (line is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(line), line, "Line number must be at least 1.");
        }

        if (column is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(column), column, "Column number must be at least 1.");
        }

        Line = line;
        Column = column;
        SourceName = string.IsNullOrWhiteSpace(sourceName) ? null : sourceName.Trim();
    }

    /// <summary>Gets the one-based line number, if known.</summary>
    public int? Line { get; }

    /// <summary>Gets the one-based column number, if known.</summary>
    public int? Column { get; }

    /// <summary>Gets the logical source name, if available.</summary>
    public string? SourceName { get; }
}
