using System;

namespace MarkupToPlain.Core.Diagnostics;

/// <summary>Represents a structured diagnostic emitted during detection, reading, validation, or conversion.</summary>
public sealed record Diagnostic
{
    /// <summary>Initializes a new <see cref="Diagnostic"/> instance.</summary>
    /// <param name="code">Stable diagnostic code.</param>
    /// <param name="severity">Diagnostic severity.</param>
    /// <param name="message">Human-readable diagnostic message.</param>
    /// <param name="location">Optional source location.</param>
    /// <param name="suggestion">Optional remediation hint.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="code"/> or <paramref name="message"/> is null or whitespace.</exception>
    public Diagnostic(
        string code,
        DiagnosticSeverity severity,
        string message,
        DiagnosticLocation? location = null,
        string? suggestion = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        Code = code.Trim();
        Severity = severity;
        Message = message.Trim();
        Location = location;
        Suggestion = string.IsNullOrWhiteSpace(suggestion) ? null : suggestion.Trim();
    }

    /// <summary>Gets the stable diagnostic code.</summary>
    public string Code { get; }

    /// <summary>Gets the diagnostic severity.</summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>Gets the diagnostic message.</summary>
    public string Message { get; }

    /// <summary>Gets the optional location within the source.</summary>
    public DiagnosticLocation? Location { get; }

    /// <summary>Gets an optional remediation suggestion.</summary>
    public string? Suggestion { get; }
}
