namespace MarkupToPlain.Core.Diagnostics;

/// <summary>Represents the severity level of a conversion or validation diagnostic.</summary>
public enum DiagnosticSeverity
{
    /// <summary>Informational diagnostic.</summary>
    Info = 0,

    /// <summary>Non-fatal warning.</summary>
    Warning = 1,

    /// <summary>Notice that some source semantics or structure could not be preserved.</summary>
    InformationLoss = 2,

    /// <summary>Fatal error preventing completion.</summary>
    Error = 3
}
